using System.Globalization;
using System.Text.Json;
using JobRadar.Application.Common;
using JobRadar.Domain.Entities;
using JobRadar.Domain.Interfaces;
using Microsoft.Extensions.Configuration;

namespace JobRadar.Infrastructure.Sources;

/// <summary>
/// Conector direto para a API pública de boards do Greenhouse
/// (<c>https://boards-api.greenhouse.io/v1/boards/{board}/jobs?content=true</c>).
/// </summary>
public sealed class GreenhouseSource : IJobSource
{
    private static readonly string[] DefaultBoards = ["vercel", "planetscale"];
    private readonly HttpClient _httpClient;
    private readonly string[] _boards;

    public string Name => "Greenhouse";

    public GreenhouseSource(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "JobRadar/1.0");

        var configured = configuration.GetSection("AtsSources:Greenhouse").Get<string[]>();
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
                var endpoint = $"https://boards-api.greenhouse.io/v1/boards/{Uri.EscapeDataString(board)}/jobs?content=true";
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
                    var url = item.TryGetProperty("absolute_url", out var u) ? u.GetString() : null;
                    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(url))
                        continue;

                    var location = item.TryGetProperty("location", out var loc) &&
                                   loc.ValueKind == JsonValueKind.Object &&
                                   loc.TryGetProperty("name", out var locName)
                        ? locName.GetString() ?? "Remote"
                        : "Remote";

                    var publishedAt = item.TryGetProperty("updated_at", out var upd) &&
                                      DateTimeOffset.TryParse(upd.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto)
                        ? dto.UtcDateTime
                        : DateTime.UtcNow;

                    var contentHtml = item.TryGetProperty("content", out var c) ? c.GetString() : string.Empty;
                    var plainContent = JobPostingParser.StripHtml(contentHtml);
                    var skills = CareerMatcher.DetectSkills($"{title} {plainContent}").ToList();

                    results.Add(Job.Create(title, companyName, location, url, publishedAt, skills, Name));
                }
            }
            catch
            {
                continue;
            }
        }

        return results;
    }
}
