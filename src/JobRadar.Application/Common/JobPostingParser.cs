using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using JobRadar.Domain.Entities;
using JobRadar.Domain.ValueObjects;

namespace JobRadar.Application.Common;

/// <summary>
/// Parser puro e determinístico para páginas públicas de vagas.
/// Prioriza dados estruturados <c>application/ld+json</c> (<c>schema.org/JobPosting</c>,
/// adotado por Gupy, Workable, ProgramaThor e portais corporativos) e faz fallback
/// seguro para metatags OpenGraph / HTML padrão.
/// </summary>
public static partial class JobPostingParser
{
    private static readonly string[] InvalidTitles =
    [
        "404", "not found", "page not found", "página não encontrada",
        "access denied", "just a moment...", "attention required!"
    ];

    [GeneratedRegex(@"<script[^>]*type\s*=\s*[""']application/ld\+json[""'][^>]*>([\s\S]*?)</script>", RegexOptions.IgnoreCase)]
    private static partial Regex JsonLdScriptRegex();

    [GeneratedRegex(@"<meta\s+[^>]*?(?:property|name)\s*=\s*[""']([^""']+)[""'][^>]*?content\s*=\s*[""']([^""']*)[""'][^>]*?>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaPropFirstRegex();

    [GeneratedRegex(@"<meta\s+[^>]*?content\s*=\s*[""']([^""']*)[""'][^>]*?(?:property|name)\s*=\s*[""']([^""']+)[""'][^>]*?>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaContentFirstRegex();

    [GeneratedRegex(@"<title[^>]*>([\s\S]*?)</title>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlTitleRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagsRegex();

    [GeneratedRegex(@"((?:R\$|\$|€|£|USD|BRL|EUR|GBP)\s*\d[\d.,]*\s*[kK]?(?:\s*[-–aàto]+\s*(?:R\$|\$|€|£|USD|BRL|EUR|GBP)?\s*\d[\d.,]*\s*[kK]?)?(?:\s*(?:/|per\s+|por\s+)?(?:month|mês|mes|year|yr|ano|hour|hr))?)", RegexOptions.IgnoreCase)]
    private static partial Regex SalarySnippetRegex();

    public static Job? TryParseHtml(string? html, string canonicalUrl, string? fallbackSource = null)
    {
        if (string.IsNullOrWhiteSpace(html) || string.IsNullOrWhiteSpace(canonicalUrl))
            return null;

        if (!Uri.TryCreate(canonicalUrl, UriKind.Absolute, out var uri))
            return null;

        var source = InferSourceName(uri, fallbackSource);

        foreach (Match match in JsonLdScriptRegex().Matches(html))
        {
            var rawJson = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
            if (string.IsNullOrEmpty(rawJson))
                continue;

            var fromJsonLd = TryParseJsonLdBlock(rawJson, canonicalUrl, source, uri);
            if (fromJsonLd is not null)
                return fromJsonLd;
        }

        return TryParseMetaFallback(html, canonicalUrl, source, uri);
    }

    private static Job? TryParseJsonLdBlock(string rawJson, string canonicalUrl, string source, Uri uri)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });

            var posting = FindJobPostingElement(doc.RootElement);
            if (posting is null)
                return null;

            var node = posting.Value;
            var title = CleanPlainText(ReadString(node, "title") ?? ReadString(node, "name"));
            if (!IsValidTitle(title))
                return null;

            var company = ExtractOrganizationName(node) ?? InferCompanyFromHost(uri);
            var description = StripHtml(ReadString(node, "description"));
            var location = ExtractLocation(node);
            var publishedAt = ParseDateOrNow(ReadString(node, "datePosted"));
            var salary = ExtractJsonLdSalary(node) ?? ExtractSalaryFromText(description);
            var skills = CareerMatcher.DetectSkills($"{title} {description}").ToList();

            return Job.Create(title, company, location, canonicalUrl, publishedAt, skills, source, salary);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? FindJobPostingElement(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (IsJobPostingType(element))
                    return element;

                if (element.TryGetProperty("@graph", out var graph) && graph.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in graph.EnumerateArray())
                    {
                        var found = FindJobPostingElement(item);
                        if (found is not null)
                            return found;
                    }
                }
                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    var found = FindJobPostingElement(item);
                    if (found is not null)
                        return found;
                }
                break;
        }

        return null;
    }

    private static bool IsJobPostingType(JsonElement obj)
    {
        if (!obj.TryGetProperty("@type", out var typeProp))
            return false;

        if (typeProp.ValueKind == JsonValueKind.String)
            return typeProp.GetString()?.Contains("JobPosting", StringComparison.OrdinalIgnoreCase) == true;

        if (typeProp.ValueKind == JsonValueKind.Array)
        {
            return typeProp.EnumerateArray().Any(item =>
                item.ValueKind == JsonValueKind.String &&
                item.GetString()?.Contains("JobPosting", StringComparison.OrdinalIgnoreCase) == true);
        }

        return false;
    }

    private static string? ExtractOrganizationName(JsonElement node)
    {
        if (!node.TryGetProperty("hiringOrganization", out var org))
            return null;

        if (org.ValueKind == JsonValueKind.String)
            return CleanPlainText(org.GetString());

        if (org.ValueKind == JsonValueKind.Object)
            return CleanPlainText(ReadString(org, "name"));

        return null;
    }

    private static string ExtractLocation(JsonElement node)
    {
        var locationType = ReadString(node, "jobLocationType");
        if (!string.IsNullOrWhiteSpace(locationType) &&
            locationType.Contains("TELECOMMUTE", StringComparison.OrdinalIgnoreCase))
        {
            return "Remote";
        }

        if (node.TryGetProperty("jobLocation", out var loc))
        {
            var place = loc.ValueKind == JsonValueKind.Array && loc.GetArrayLength() > 0
                ? loc[0]
                : loc;

            if (place.ValueKind == JsonValueKind.Object)
            {
                if (place.TryGetProperty("address", out var addr))
                {
                    if (addr.ValueKind == JsonValueKind.String)
                        return CleanPlainText(addr.GetString()) is { Length: > 0 } s ? s : "Remote";

                    if (addr.ValueKind == JsonValueKind.Object)
                    {
                        var parts = new[]
                        {
                            ReadString(addr, "addressLocality"),
                            ReadString(addr, "addressRegion"),
                            ReadCountry(addr)
                        }
                        .Select(CleanPlainText)
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                        if (parts.Count > 0)
                            return string.Join(", ", parts);
                    }
                }

                var name = CleanPlainText(ReadString(place, "name"));
                if (!string.IsNullOrWhiteSpace(name))
                    return name;
            }
        }

        return "Remote";
    }

    private static string? ReadCountry(JsonElement addr)
    {
        if (!addr.TryGetProperty("addressCountry", out var country))
            return null;

        return country.ValueKind switch
        {
            JsonValueKind.String => country.GetString(),
            JsonValueKind.Object => ReadString(country, "name"),
            _ => null
        };
    }

    private static SalaryRange? ExtractJsonLdSalary(JsonElement node)
    {
        if (!node.TryGetProperty("baseSalary", out var baseSalary))
            return null;

        if (baseSalary.ValueKind == JsonValueKind.String)
            return SalaryParser.TryParse(baseSalary.GetString());

        if (baseSalary.ValueKind != JsonValueKind.Object)
            return null;

        var currency = ReadString(baseSalary, "currency");
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            return null;

        decimal? min = ReadDecimal(baseSalary, "minValue");
        decimal? max = ReadDecimal(baseSalary, "maxValue");
        var unitText = ReadString(baseSalary, "unitText");

        if (baseSalary.TryGetProperty("value", out var valProp))
        {
            if (valProp.ValueKind == JsonValueKind.Number && valProp.TryGetDecimal(out var single) && single > 0)
            {
                min ??= single;
            }
            else if (valProp.ValueKind == JsonValueKind.Object)
            {
                min ??= ReadDecimal(valProp, "minValue") ?? ReadDecimal(valProp, "value");
                max ??= ReadDecimal(valProp, "maxValue");
                unitText ??= ReadString(valProp, "unitText");
            }
        }

        if (min is null or <= 0)
            return null;

        var period = (unitText ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "MONTH" or "MONTHLY" => SalaryPeriod.Month,
            "WEEK" or "WEEKLY" => SalaryPeriod.Week,
            "DAY" or "DAILY" => SalaryPeriod.Day,
            "HOUR" or "HOURLY" => SalaryPeriod.Hour,
            _ => SalaryPeriod.Year
        };

        return new SalaryRange(min.Value, max is > 0 && max >= min ? max : null, currency, period);
    }

    private static Job? TryParseMetaFallback(string html, string canonicalUrl, string source, Uri uri)
    {
        var metas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in MetaPropFirstRegex().Matches(html))
            metas.TryAdd(m.Groups[1].Value.Trim(), CleanPlainText(m.Groups[2].Value));

        foreach (Match m in MetaContentFirstRegex().Matches(html))
            metas.TryAdd(m.Groups[2].Value.Trim(), CleanPlainText(m.Groups[1].Value));

        var title = metas.GetValueOrDefault("og:title")
                    ?? metas.GetValueOrDefault("twitter:title")
                    ?? (HtmlTitleRegex().Match(html) is { Success: true } tm ? CleanPlainText(tm.Groups[1].Value) : string.Empty);

        if (!IsValidTitle(title))
            return null;

        var company = metas.GetValueOrDefault("og:site_name");
        if (string.IsNullOrWhiteSpace(company))
            company = InferCompanyFromHost(uri);

        var description = metas.GetValueOrDefault("og:description")
                          ?? metas.GetValueOrDefault("description")
                          ?? string.Empty;

        var location = description.Contains("remote", StringComparison.OrdinalIgnoreCase) ||
                       description.Contains("remoto", StringComparison.OrdinalIgnoreCase) ||
                       title.Contains("remote", StringComparison.OrdinalIgnoreCase)
            ? "Remote"
            : "Não informada";

        var skills = CareerMatcher.DetectSkills($"{title} {description}").ToList();
        var salary = ExtractSalaryFromText(description);

        return Job.Create(title, company, location, canonicalUrl, DateTime.UtcNow, skills, source, salary);
    }

    private static SalaryRange? ExtractSalaryFromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var direct = SalaryParser.TryParse(text);
        if (direct is not null)
            return direct;

        foreach (Match match in SalarySnippetRegex().Matches(text))
        {
            var parsed = SalaryParser.TryParse(match.Groups[1].Value);
            if (parsed is not null)
                return parsed;
        }

        return null;
    }

    public static string InferSourceName(Uri uri, string? fallback = null)
    {
        var host = uri.DnsSafeHost.ToLowerInvariant();
        if (host.EndsWith("gupy.io", StringComparison.Ordinal)) return "Gupy";
        if (host.Contains("greenhouse.io", StringComparison.Ordinal)) return "Greenhouse";
        if (host.Contains("lever.co", StringComparison.Ordinal)) return "Lever";
        if (host.Contains("ashbyhq.com", StringComparison.Ordinal)) return "Ashby";
        if (host.Contains("workable.com", StringComparison.Ordinal)) return "Workable";
        if (host.Contains("programathor.com.br", StringComparison.Ordinal)) return "ProgramaThor";
        if (host.Contains("inhire.app", StringComparison.Ordinal)) return "Inhire";
        return !string.IsNullOrWhiteSpace(fallback) ? fallback.Trim() : "ExternalURL";
    }

    private static string InferCompanyFromHost(Uri uri)
    {
        var parts = uri.DnsSafeHost.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return "Empresa externa";

        var candidate = parts[0].Equals("www", StringComparison.OrdinalIgnoreCase) ||
                        parts[0].Equals("careers", StringComparison.OrdinalIgnoreCase) ||
                        parts[0].Equals("jobs", StringComparison.OrdinalIgnoreCase)
            ? (parts.Length > 1 ? parts[1] : parts[0])
            : parts[0];

        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(candidate.Replace('-', ' '));
    }

    private static bool IsValidTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length < 3)
            return false;

        var trimmed = title.Trim();
        return !InvalidTitles.Any(bad => string.Equals(trimmed, bad, StringComparison.OrdinalIgnoreCase));
    }

    public static string StripHtml(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var decoded = WebUtility.HtmlDecode(raw);
        var withoutTags = HtmlTagsRegex().Replace(decoded, " ");
        return CleanPlainText(withoutTags);
    }

    private static string CleanPlainText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var decoded = WebUtility.HtmlDecode(raw);
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    private static string? ReadString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    private static decimal? ReadDecimal(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el))
            return null;

        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var num))
            return num;

        if (el.ValueKind == JsonValueKind.String &&
            decimal.TryParse(el.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static DateTime ParseDateOrNow(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) &&
        DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto)
            ? dto.UtcDateTime
            : DateTime.UtcNow;
}
