using System.Globalization;
using System.Text.Json;
using JobRadar.Application.Common;
using JobRadar.Domain.Entities;
using JobRadar.Domain.Interfaces;
using JobRadar.Domain.ValueObjects;
using Microsoft.Extensions.Configuration;

namespace JobRadar.Infrastructure.Sources;

/// <summary>
/// Conector direto para a API pública de job boards da Ashby
/// (<c>https://api.ashbyhq.com/posting-api/job-board/{board}?includeCompensation=true</c>).
/// </summary>
public sealed class AshbySource : IJobSource
{
    private static readonly string[] DefaultBoards = ["linear", "supabase"];
    private readonly HttpClient _httpClient;
    private readonly string[] _boards;

    public string Name => "Ashby";

    public AshbySource(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "JobRadar/1.0");

        var configured = configuration.GetSection("AtsSources:Ashby").Get<string[]>();
        _boards = configured is { Length: > 0 }
            ? configured.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
            : DefaultBoards;
    }

    public async Task<IEnumerable<Job>> FetchJobsAsync()
    {
        var results = new List<Job>();

        foreach (var board in _boards)
        {
            try
            {
                var endpoint = $"https://api.ashbyhq.com/posting-api/job-board/{Uri.EscapeDataString(board)}?includeCompensation=true";
                using var response = await _httpClient.GetAsync(endpoint);
                if (!response.IsSuccessStatusCode)
                    continue;

                await using var stream = await response.Content.ReadAsStreamAsync();
                using var doc = await JsonDocument.ParseAsync(stream);
                if (!doc.RootElement.TryGetProperty("jobs", out var jobsArray) || jobsArray.ValueKind != JsonValueKind.Array)
                    continue;

                var companyName = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(board.Replace('-', ' '));

                foreach (var item in jobsArray.EnumerateArray().Take(40))
                {
                    var title = item.TryGetProperty("title", out var t) ? t.GetString() : null;
                    var url = item.TryGetProperty("jobUrl", out var u) ? u.GetString() : null;
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(url))
                        continue;

                    var rawLoc = item.TryGetProperty("location", out var l) ? l.GetString() : null;
                    var isRemote = item.TryGetProperty("isRemote", out var rem) && rem.ValueKind == JsonValueKind.True;
                    var location = isRemote && (string.IsNullOrWhiteSpace(rawLoc) || !rawLoc.Contains("remote", StringComparison.OrdinalIgnoreCase))
                        ? (string.IsNullOrWhiteSpace(rawLoc) ? "Remote" : $"{rawLoc} (Remote)")
                        : (string.IsNullOrWhiteSpace(rawLoc) ? "Remote" : rawLoc);

                    var publishedAt = item.TryGetProperty("publishedAt", out var pub) &&
                                      DateTimeOffset.TryParse(pub.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto)
                        ? dto.UtcDateTime
                        : DateTime.UtcNow;

                    var desc = item.TryGetProperty("descriptionPlain", out var dp)
                        ? dp.GetString()
                        : (item.TryGetProperty("descriptionHtml", out var dh) ? JobPostingParser.StripHtml(dh.GetString()) : string.Empty);

                    var skills = CareerMatcher.DetectSkills($"{title} {desc}").ToList();
                    var salary = ExtractCompensation(item);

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

    private static SalaryRange? ExtractCompensation(JsonElement item)
    {
        if (!item.TryGetProperty("compensation", out var comp) ||
            comp.ValueKind != JsonValueKind.Object ||
            !comp.TryGetProperty("summaryComponents", out var components) ||
            components.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var c in components.EnumerateArray())
        {
            var type = c.TryGetProperty("compensationType", out var ct) ? ct.GetString() : null;
            if (!string.Equals(type, "Salary", StringComparison.OrdinalIgnoreCase))
                continue;

            var currency = c.TryGetProperty("currencyCode", out var cc) ? cc.GetString() : null;
            if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
                continue;

            decimal? min = c.TryGetProperty("minValue", out var minEl) && minEl.ValueKind == JsonValueKind.Number && minEl.TryGetDecimal(out var minVal) && minVal > 0 ? minVal : null;
            decimal? max = c.TryGetProperty("maxValue", out var maxEl) && maxEl.ValueKind == JsonValueKind.Number && maxEl.TryGetDecimal(out var maxVal) && maxVal > 0 ? maxVal : null;
            if (min is null && max is null)
                continue;

            var interval = (c.TryGetProperty("interval", out var iv) ? iv.GetString() : null)?.ToUpperInvariant() ?? string.Empty;
            var period = interval.Contains("MONTH", StringComparison.Ordinal) ? SalaryPeriod.Month
                : interval.Contains("HOUR", StringComparison.Ordinal) ? SalaryPeriod.Hour
                : interval.Contains("WEEK", StringComparison.Ordinal) ? SalaryPeriod.Week
                : interval.Contains("DAY", StringComparison.Ordinal) ? SalaryPeriod.Day
                : SalaryPeriod.Year;

            var floor = min ?? max!.Value;
            return new SalaryRange(floor, max is not null && max >= floor ? max : null, currency, period);
        }

        return null;
    }
}
