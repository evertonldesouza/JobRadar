using System.Text.RegularExpressions;
using JobRadar.API.Extensions;
using JobRadar.Application.Abstractions;
using JobRadar.Domain.Entities;
using JobRadar.Infrastructure.Persistence;
using JobRadar.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace JobRadar.API.Controllers;

[ApiController]
[Authorize]
[Route("api/career")]
public sealed class CareerController(AppDbContext db, IResumeTextExtractor resumeTextExtractor) : ControllerBase
{
    private static readonly string[] SkillCatalog = [
        "C#", ".NET", "ASP.NET", "java", "python", "javascript", "typescript", "react", "angular", "vue",
        "Node.js", "nodejs", "sql", "postgresql", "mysql", "mongodb", "redis", "aws", "azure", "gcp",
        "docker", "kubernetes", "terraform", "graphql", "rest", "api", "go", "golang", "rust", "ruby",
        "php", "swift", "kotlin", "flutter", "react native", "machine learning", "ai/ml", "data science",
        "power bi", "linux", "git", "ci/cd", "html", "css", "elasticsearch", "microservices", "jira"
    ];

    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var profile = await db.ApplicantProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        return Ok(ToProfile(profile));
    }

    [HttpPut("profile")]
    public async Task<IActionResult> SaveProfile([FromBody] ProfileRequest request, CancellationToken ct)
    {
        if (request.Skills?.Count > 50 || request.PreferredRoles?.Count > 50 || request.PreferredLocations?.Count > 50)
            return BadRequest(new { error = "Cada lista aceita no máximo 50 itens." });
        if (request.MinimumSalary < 0)
            return BadRequest(new { error = "Pretensão salarial não pode ser negativa." });

        var userId = User.GetUserId();
        var profile = await db.ApplicantProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (profile is null)
        {
            profile = ApplicantProfile.Create(userId, request.Headline, request.Skills, request.PreferredRoles,
                request.PreferredLocations, request.WorkMode, request.EmploymentType, request.MinimumSalary, request.SalaryCurrency);
            db.ApplicantProfiles.Add(profile);
        }
        else
            profile.Update(request.Headline, request.Skills, request.PreferredRoles, request.PreferredLocations,
                request.WorkMode, request.EmploymentType, request.MinimumSalary, request.SalaryCurrency);
        await db.SaveChangesAsync(ct);
        return Ok(ToProfile(profile));
    }

    /// <summary>Analisa texto colado; o conteúdo bruto não é armazenado.</summary>
    [HttpPost("resume/analyze")]
    [RequestSizeLimit(120_000)]
    public Task<IActionResult> AnalyzeResume([FromBody] ResumeRequest request, CancellationToken ct) =>
        AnalyzeResumeText(request?.Text, ct);

    /// <summary>Extrai e analisa PDF, DOCX, TXT ou Markdown sem guardar o documento ou seu texto bruto.</summary>
    [HttpPost("resume/upload")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(5 * 1024 * 1024 + 64 * 1024)]
    public async Task<IActionResult> UploadResume([FromForm] IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "Selecione um arquivo de currículo." });
        if (file.Length > ResumeTextExtractor.MaxFileBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "O arquivo excede o limite de 5 MiB." });

        try
        {
            await using var stream = file.OpenReadStream();
            var text = await resumeTextExtractor.ExtractTextAsync(stream, file.FileName, ct);
            return await AnalyzeResumeText(text, ct);
        }
        catch (ResumeExtractionException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private async Task<IActionResult> AnalyzeResumeText(string? rawText, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawText) || rawText.Length > ResumeTextExtractor.MaxTextCharacters)
            return BadRequest(new { error = "Envie um currículo com texto legível (máximo 100 mil caracteres)." });

        var text = Normalize(rawText);
        var detected = SkillCatalog.Where(skill => ContainsSkill(text, skill)).ToList();
        var titleHints = new[] { "software engineer", "engenheiro de software", "backend", "back-end", "frontend", "front-end", "full stack", "fullstack", "data engineer", "devops", "product manager", "qa engineer" }
            .Where(term => text.Contains(term, StringComparison.OrdinalIgnoreCase)).Distinct().ToList();
        var userId = User.GetUserId();
        var profile = await db.ApplicantProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (profile is null)
        {
            profile = ApplicantProfile.Create(userId, titleHints.FirstOrDefault(), detected, titleHints, [], "any", "any", null, "USD");
            db.ApplicantProfiles.Add(profile);
        }
        else
        {
            var previous = profile.Skills.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            profile.Update(string.IsNullOrWhiteSpace(profile.Headline) ? titleHints.FirstOrDefault() : profile.Headline,
                previous.Concat(detected).Distinct(StringComparer.OrdinalIgnoreCase),
                profile.PreferredRoles.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Concat(titleHints).Distinct(StringComparer.OrdinalIgnoreCase),
                profile.PreferredLocations.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
                profile.WorkMode, profile.EmploymentType, profile.MinimumSalary, profile.SalaryCurrency);
        }
        await db.SaveChangesAsync(ct);
        return Ok(new { detectedSkills = detected, roleSuggestions = titleHints, profile = ToProfile(profile), resumeStored = false });
    }

    [HttpGet("matches")]
    public async Task<IActionResult> GetMatches([FromQuery] int limit = 30, CancellationToken ct = default)
    {
        var userId = User.GetUserId();
        var profile = await db.ApplicantProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (profile is null || (string.IsNullOrWhiteSpace(profile.Skills) && string.IsNullOrWhiteSpace(profile.PreferredRoles)))
            return Conflict(new { error = "Complete seu perfil ou analise o texto do currículo antes de ver recomendações." });

        limit = Math.Clamp(limit, 1, 100);
        var skills = Split(profile.Skills).Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var roles = Split(profile.PreferredRoles).Select(Normalize).ToArray();
        var locations = Split(profile.PreferredLocations).Select(Normalize).ToArray();
        var jobs = await db.Jobs.AsNoTracking().OrderByDescending(x => x.PublishedAt).Take(2000).ToListAsync(ct);
        var tracked = await db.JobApplications.AsNoTracking().Where(x => x.UserId == userId).Select(x => x.JobId).ToListAsync(ct);

        var matches = jobs.Select(job =>
        {
            var searchable = Normalize(string.Join(' ', job.Title, job.Company, job.Location, string.Join(' ', job.Technologies)));
            var matchedSkills = skills.Where(skill => ContainsSkill(searchable, skill)).ToList();
            var matchedRoles = roles.Where(role => searchable.Contains(role, StringComparison.OrdinalIgnoreCase)).ToList();
            var locationMatch = locations.Length > 0 && locations.Any(loc => searchable.Contains(loc, StringComparison.OrdinalIgnoreCase));
            var score = 0;
            if (skills.Count > 0) score += (int)Math.Round(70d * matchedSkills.Count / skills.Count);
            if (matchedRoles.Count > 0) score += 20;
            if (locationMatch || profile.WorkMode == "remote" && searchable.Contains("remote")) score += 10;
            if (score > 100) score = 100;
            var reasons = new List<string>();
            if (matchedSkills.Count > 0) reasons.Add("Competências: " + string.Join(", ", matchedSkills));
            if (matchedRoles.Count > 0) reasons.Add("Cargo relacionado: " + string.Join(", ", matchedRoles));
            if (locationMatch) reasons.Add("Localização compatível");
            if (reasons.Count == 0) reasons.Add("Compatibilidade parcial por título, descrição disponível e preferências");
            return new { score, reasons, job.Id, job.Title, job.Company, job.Location, job.Url, job.Source, job.PublishedAt, job.Technologies, job.SalaryMin, job.SalaryMax, job.SalaryCurrency, Applied = tracked.Contains(job.Id) };
        }).Where(x => x.score > 0).OrderByDescending(x => x.score).ThenByDescending(x => x.PublishedAt).Take(limit).ToList();
        return Ok(new { matches, profileComplete = true, matching = "keyword-v1" });
    }

    [HttpGet("applications")]
    public async Task<IActionResult> GetApplications(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var rows = await db.JobApplications.AsNoTracking().Where(x => x.UserId == userId)
            .Join(db.Jobs.AsNoTracking(), a => a.JobId, j => j.Id, (a, j) => new { a.Id, a.JobId, a.Status, a.Notes, a.CreatedAt, a.UpdatedAt, job = new { j.Title, j.Company, j.Url, j.Location, j.Source } })
            .OrderByDescending(x => x.UpdatedAt).Take(300).ToListAsync(ct);
        return Ok(rows);
    }

    /// <summary>Cria registro de candidatura intencionalmente; não envia dados a sites de terceiros.</summary>
    [HttpPost("applications/{jobId:guid}")]
    public async Task<IActionResult> StartApplication(Guid jobId, CancellationToken ct)
    {
        var userId = User.GetUserId();
        if (!await db.Jobs.AnyAsync(x => x.Id == jobId, ct)) return NotFound();
        var existing = await db.JobApplications.FirstOrDefaultAsync(x => x.UserId == userId && x.JobId == jobId, ct);
        if (existing is null)
        {
            existing = JobApplication.Create(userId, jobId);
            db.JobApplications.Add(existing);
            await db.SaveChangesAsync(ct);
        }
        return Ok(new { application = existing, message = "Registro criado. A candidatura ainda não foi enviada; abra a vaga e conclua o processo no site da empresa." });
    }

    [HttpPut("applications/{id:guid}")]
    public async Task<IActionResult> UpdateApplication(Guid id, [FromBody] ApplicationUpdateRequest request, CancellationToken ct)
    {
        var app = await db.JobApplications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == User.GetUserId(), ct);
        if (app is null) return NotFound();
        try { app.Update(request.Status, request.Notes); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
        await db.SaveChangesAsync(ct);
        return Ok(app);
    }

    private static ProfileResponse ToProfile(ApplicantProfile? p) => p is null
        ? new("", [], [], [], "any", "any", null, "USD", null)
        : new(p.Headline, Split(p.Skills), Split(p.PreferredRoles), Split(p.PreferredLocations), p.WorkMode, p.EmploymentType, p.MinimumSalary, p.SalaryCurrency, p.UpdatedAt);
    private static string[] Split(string value) => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    private static string Normalize(string value) => Regex.Replace(value.ToLowerInvariant(), @"[^\p{L}\p{N}#+.]+", " ").Trim();
    private static bool ContainsSkill(string text, string skill)
    {
        var normalized = Normalize(skill);
        var pattern = @"(?<![\p{L}\p{N}])" + Regex.Escape(normalized).Replace(" ", @"\s+") + @"(?![\p{L}\p{N}])";
        return Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase);
    }
}

public sealed record ProfileRequest(string? Headline, List<string>? Skills, List<string>? PreferredRoles,
    List<string>? PreferredLocations, string? WorkMode, string? EmploymentType, int? MinimumSalary, string? SalaryCurrency);
public sealed record ResumeRequest(string Text);
public sealed record ApplicationUpdateRequest(string Status, string? Notes);
public sealed record ProfileResponse(string Headline, string[] Skills, string[] PreferredRoles, string[] PreferredLocations,
    string WorkMode, string EmploymentType, int? MinimumSalary, string SalaryCurrency, DateTime? UpdatedAt);
