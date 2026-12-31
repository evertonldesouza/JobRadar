using JobRadar.API.Extensions;
using JobRadar.Application.Abstractions;
using JobRadar.Application.Common;
using JobRadar.Application.UseCases.Jobs;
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
public sealed class CareerController(
    AppDbContext db,
    IResumeTextExtractor resumeTextExtractor,
    IExternalJobImporter externalJobImporter) : ControllerBase
{
    private static readonly SemaphoreSlim ImportLock = new(1, 1);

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

        var detected = CareerMatcher.DetectSkills(rawText);
        var titleHints = CareerMatcher.SuggestRoles(rawText);
        var userId = User.GetUserId();
        var profile = await db.ApplicantProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (profile is null)
        {
            profile = ApplicantProfile.Create(userId, titleHints.FirstOrDefault(), detected, titleHints, [], "any", "any", null, "USD");
            db.ApplicantProfiles.Add(profile);
        }
        else
        {
            var previous = Split(profile.Skills);
            profile.Update(string.IsNullOrWhiteSpace(profile.Headline) ? titleHints.FirstOrDefault() : profile.Headline,
                previous.Concat(detected).Distinct(StringComparer.OrdinalIgnoreCase),
                Split(profile.PreferredRoles).Concat(titleHints).Distinct(StringComparer.OrdinalIgnoreCase),
                Split(profile.PreferredLocations),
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
        var jobs = await db.Jobs.AsNoTracking().OrderByDescending(x => x.PublishedAt).Take(2000).ToListAsync(ct);
        var tracked = (await db.JobApplications.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => x.JobId)
            .ToListAsync(ct))
            .ToHashSet();

        var matches = jobs.Select(job =>
        {
            var isApplied = tracked.Contains(job.Id);
            var eval = CareerMatcher.Evaluate(profile, job, isApplied);
            return new
            {
                score = eval.Score,
                matchedSkills = eval.MatchedSkills,
                missingSkills = eval.MissingSkills,
                reasons = eval.Reasons,
                applicationKit = eval.ApplicationKit,
                job.Id,
                job.Title,
                job.Company,
                job.Location,
                job.Url,
                job.Source,
                job.PublishedAt,
                job.Technologies,
                job.SalaryMin,
                job.SalaryMax,
                job.SalaryCurrency,
                Applied = isApplied
            };
        })
        .Where(x => x.score > 0)
        .OrderByDescending(x => x.score)
        .ThenByDescending(x => x.PublishedAt)
        .Take(limit)
        .ToList();

        return Ok(new { matches, profileComplete = true, matching = "gap-analysis-v2" });
    }

    /// <summary>
    /// Importa uma vaga externa pública por URL (Gupy, Greenhouse, Lever, Ashby ou página com JobPosting/OpenGraph),
    /// deduplica idempotentemente, calcula o Gap Analysis contra o perfil do usuário e opcionalmente inicia o acompanhamento.
    /// </summary>
    [HttpPost("jobs/import-url")]
    public async Task<IActionResult> ImportExternalJobUrl([FromBody] ImportExternalJobRequest? request, CancellationToken ct)
    {
        var guard = ExternalUrlGuard.Validate(request?.Url);
        if (!guard.IsValid || guard.CanonicalUri is null)
            return BadRequest(new { error = guard.ErrorMessage ?? "URL inválida." });

        var canonicalUrl = guard.CanonicalUri.ToString();
        var userId = User.GetUserId();

        await ImportLock.WaitAsync(ct);
        Job job;
        var created = false;
        var tracked = false;
        try
        {
            var existingJob = await db.Jobs.FirstOrDefaultAsync(x => x.Url == canonicalUrl, ct);
            if (existingJob is not null)
            {
                job = existingJob;
            }
            else
            {
                var fetched = await externalJobImporter.FetchJobFromUrlAsync(canonicalUrl, ct);
                if (fetched.Job is null)
                {
                    return fetched.IsValidationError
                        ? BadRequest(new { error = fetched.ErrorMessage ?? "URL inválida." })
                        : UnprocessableEntity(new { error = fetched.ErrorMessage ?? "Não foi possível extrair os dados da vaga." });
                }

                var candidate = fetched.Job;
                var duplicateByKey = await db.Jobs.FirstOrDefaultAsync(
                    x => x.Url == candidate.Url ||
                         (x.Title.ToLower() == candidate.Title.ToLower() && x.Company.ToLower() == candidate.Company.ToLower()),
                    ct);

                if (duplicateByKey is not null)
                {
                    job = duplicateByKey;
                }
                else
                {
                    db.Jobs.Add(candidate);
                    await db.SaveChangesAsync(ct);
                    JobsCache.Invalidate();
                    job = candidate;
                    created = true;
                }
            }

            var existingApp = await db.JobApplications.FirstOrDefaultAsync(
                x => x.UserId == userId && x.JobId == job.Id, ct);

            if (request?.TrackApplication == true && existingApp is null)
            {
                existingApp = JobApplication.Create(userId, job.Id);
                db.JobApplications.Add(existingApp);
                await db.SaveChangesAsync(ct);
            }

            tracked = existingApp is not null;
        }
        finally
        {
            ImportLock.Release();
        }

        var profile = await db.ApplicantProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        var eval = CareerMatcher.Evaluate(profile, job, tracked);

        return Ok(new
        {
            created,
            tracked,
            job = new
            {
                job.Id,
                job.Title,
                job.Company,
                job.Location,
                job.Url,
                job.Source,
                job.PublishedAt,
                job.Technologies,
                job.SalaryMin,
                job.SalaryMax,
                job.SalaryCurrency,
                job.SalaryPeriod
            },
            match = new
            {
                score = eval.Score,
                matchedSkills = eval.MatchedSkills,
                missingSkills = eval.MissingSkills,
                reasons = eval.Reasons,
                applicationKit = eval.ApplicationKit
            },
            message = tracked
                ? "Vaga analisada e adicionada ao seu acompanhamento. Conclua o envio diretamente no portal oficial da empresa."
                : "Vaga analisada com sucesso."
        });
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
}

public sealed record ProfileRequest(string? Headline, List<string>? Skills, List<string>? PreferredRoles,
    List<string>? PreferredLocations, string? WorkMode, string? EmploymentType, int? MinimumSalary, string? SalaryCurrency);
public sealed record ResumeRequest(string Text);
public sealed record ImportExternalJobRequest(string? Url, bool TrackApplication = false);
public sealed record ApplicationUpdateRequest(string Status, string? Notes);
public sealed record ProfileResponse(string Headline, string[] Skills, string[] PreferredRoles, string[] PreferredLocations,
    string WorkMode, string EmploymentType, int? MinimumSalary, string SalaryCurrency, DateTime? UpdatedAt);
