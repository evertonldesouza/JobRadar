namespace JobRadar.Domain.Entities;

/// <summary>Preferências profissionais e competências usadas para recomendar vagas.</summary>
public class ApplicantProfile
{
    public Guid UserId { get; private set; }
    public string Headline { get; private set; } = "";
    public string Skills { get; private set; } = "";
    public string PreferredRoles { get; private set; } = "";
    public string PreferredLocations { get; private set; } = "";
    public string WorkMode { get; private set; } = "any";
    public string EmploymentType { get; private set; } = "any";
    public int? MinimumSalary { get; private set; }
    public string SalaryCurrency { get; private set; } = "USD";
    public DateTime UpdatedAt { get; private set; }

    protected ApplicantProfile() { }

    public static ApplicantProfile Create(Guid userId, string? headline, IEnumerable<string>? skills,
        IEnumerable<string>? roles, IEnumerable<string>? locations, string? workMode,
        string? employmentType, int? minimumSalary, string? salaryCurrency)
    {
        var profile = new ApplicantProfile { UserId = userId };
        profile.Update(headline, skills, roles, locations, workMode, employmentType, minimumSalary, salaryCurrency);
        return profile;
    }

    public void Update(string? headline, IEnumerable<string>? skills, IEnumerable<string>? roles,
        IEnumerable<string>? locations, string? workMode, string? employmentType,
        int? minimumSalary, string? salaryCurrency)
    {
        Headline = Clean(headline, 200);
        Skills = Join(skills, 1000);
        PreferredRoles = Join(roles, 1000);
        PreferredLocations = Join(locations, 1000);
        WorkMode = NormalizeChoice(workMode, "any", "remote", "hybrid", "onsite");
        EmploymentType = NormalizeChoice(employmentType, "any", "full-time", "part-time", "contract", "internship");
        MinimumSalary = minimumSalary is >= 0 ? minimumSalary : null;
        SalaryCurrency = Clean(salaryCurrency, 3).ToUpperInvariant() is { Length: 3 } currency ? currency : "USD";
        UpdatedAt = DateTime.UtcNow;
    }

    private static string Join(IEnumerable<string>? values, int maxLength) => string.Join(", ", (values ?? [])
        .Select(x => Clean(x, 80)).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(50)).TrimTo(maxLength);
    private static string Clean(string? value, int max) => (value ?? "").Trim().Replace("\r", " ").Replace("\n", " ").TrimTo(max);
    private static string NormalizeChoice(string? value, string fallback, params string[] allowed) =>
        allowed.FirstOrDefault(x => string.Equals(x, value?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? fallback;
}

internal static class ProfileStringExtensions
{
    public static string TrimTo(this string value, int max) => value.Length <= max ? value : value[..max];
}
