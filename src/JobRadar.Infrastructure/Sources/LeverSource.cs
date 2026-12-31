using System.Globalization;
using System.Text.Json;
using JobRadar.Application.Common;
using JobRadar.Domain.Entities;
using JobRadar.Domain.Interfaces;
using JobRadar.Domain.ValueObjects;
using Microsoft.Extensions.Configuration;

namespace JobRadar.Infrastructure.Sources;

/// <summary>
/// Conector direto para a API pública de vagas do Lever
/// (<c>https://api.lever.co/v0/postings/{site}?mode=json</c>), incluindo faixa salarial estruturada.
/// </summary>
public sealed class LeverSource : IJobSource
{
    private static readonly string[] DefaultSites = ["plaid", "welocalize"];
    private readonly HttpClient _httpClient;
    private readonly string[] _sites;

    public string Name => "Lever";

    public LeverSource(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "JobRadar/1.0");

        var configured = configuration.GetSection("AtsSources:Lever").Get<string[]>();
        _sites = configured is { Length: > 0 }
            ? configured.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
            : DefaultSites;
    }

    public async Task<IEnumerable<Job>> FetchJobsAsync()
    {
        var results = new List<Job>();

        foreach (var site in _sites)
        {
            try
            {
                var endpoint = $"https://api.lever.co/v0/postings/{Uri.EscapeDataString(site)}?mode=json";
                using var response = await _httpClient.GetAsync(endpoint);
                if (!response.IsSuccessStatusCode)
                    continue;

                await using var stream = await response.Content.ReadAsStreamAsync();
                using var doc = await JsonDocument.ParseAsync(stream);
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    continue;

                var companyName = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(site.Replace('-', ' '));

                foreach (var item in doc.RootElement.EnumerateArray().Take(40))
                {
                    var title = item.TryGetProperty("text", out var t) ? t.GetString() : null;
                    var url = item.TryGetProperty("hostedUrl", out var u) ? u.GetString() : null;
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(url))
                        continue;

                    var location = ExtractLocation(item);
                    var publishedAt = item.TryGetProperty("createdAt", out var created) &&
                                      created.ValueKind == JsonValueKind.Number &&
                                      created.TryGetInt64(out var unixMs)
                        ? DateTimeOffset.FromUnixTimeMilliseconds(unixMs).UtcDateTime
                        : DateTime.UtcNow;

                    var desc = item.TryGetProperty("descriptionPlain", out var dp)
                        ? dp.GetString()
                        : (item.TryGetProperty("description", out var dh) ? JobPostingParser.StripHtml(dh.GetString()) : string.Empty);

                    var skills = CareerMatcher.DetectSkills($"{title} {desc}").ToList();
                    var salary = ExtractSalary(item);

                    results.Add(Job.Create(title, companyName, location, url, publishedAt, skills, Name, salary));
                }
            }
            catch
            {
                continue;
            }
        }

        return results;
    }

    private static string ExtractLocation(JsonElement item)
    {
        var categoryLoc = item.TryGetProperty("categories", out var cat) &&
                          cat.ValueKind == JsonValueKind.Object &&
                          cat.TryGetProperty("location", out var loc)
            ? loc.GetString()
            : null;

        var workplace = item.TryGetProperty("workplaceType", out var wp) ? wp.GetString() : null;
        if (string.Equals(workplace, "remote", StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(categoryLoc) ? "Remote" : $"{categoryLoc} (Remote)";

        return string.IsNullOrWhiteSpace(categoryLoc) ? "Remote" : categoryLoc;
    }

    private static SalaryRange? ExtractSalary(JsonElement item)
    {
        if (!item.TryGetProperty("salaryRange", out var sr) || sr.ValueKind != JsonValueKind.Object)
            return null;

        var currency = sr.TryGetProperty("currency", out var c) ? c.GetString() : null;
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            return null;

        decimal? min = sr.TryGetProperty("min", out var minEl) && minEl.ValueKind == JsonValueKind.Number && minEl.TryGetDecimal(out var minVal) && minVal > 0 ? minVal : null;
        decimal? max = sr.TryGetProperty("max", out var maxEl) && maxEl.ValueKind == JsonValueKind.Number && maxEl.TryGetDecimal(out var maxVal) && maxVal > 0 ? maxVal : null;
        if (min is null && max is null)
            return null;

        var interval = (sr.TryGetProperty("interval", out var iv) ? iv.GetString() : null)?.ToLowerInvariant() ?? string.Empty;
        var period = interval.Contains("month", StringComparison.Ordinal) ? SalaryPeriod.Month
            : interval.Contains("hour", StringComparison.Ordinal) ? SalaryPeriod.Hour
            : interval.Contains("week", StringComparison.Ordinal) ? SalaryPeriod.Week
            : interval.Contains("day", StringComparison.Ordinal) ? SalaryPeriod.Day
            : SalaryPeriod.Year;

        var floor = min ?? max!.Value;
        return new SalaryRange(floor, max is not null && max >= floor ? max : null, currency, period);
    }
}
