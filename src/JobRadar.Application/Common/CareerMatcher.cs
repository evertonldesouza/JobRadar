using System.Text.RegularExpressions;
using JobRadar.Domain.Entities;
using JobRadar.Domain.ValueObjects;

namespace JobRadar.Application.Common;

public sealed record ApplicationKitDto(
    IReadOnlyList<string> Highlights,
    IReadOnlyList<string> GapsToReview,
    IReadOnlyList<string> Checklist);

public sealed record JobMatchEvaluation(
    int Score,
    IReadOnlyList<string> MatchedSkills,
    IReadOnlyList<string> MissingSkills,
    IReadOnlyList<string> Reasons,
    ApplicationKitDto ApplicationKit);

/// <summary>
/// Motor puro e determinístico de extração de competências, normalização de sinônimos,
/// Gap Analysis (competências atendidas vs. lacunas da vaga) e geração de Application Kit.
/// </summary>
public static partial class CareerMatcher
{
    private sealed record SkillEntry(string Canonical, string[] Aliases);

    private static readonly SkillEntry[] Catalog =
    [
        new("C#", ["c#", "csharp", "c sharp"]),
        new(".NET", [".net", "dotnet", ".net core", ".net 8", ".net 9", ".net 10"]),
        new("ASP.NET", ["asp.net", "asp.net core", "aspnet", "aspnet core"]),
        new("Entity Framework", ["entity framework", "entity framework core", "ef core", "efcore"]),
        new("SQL Server", ["sql server", "ms sql server", "mssql"]),
        new("T-SQL", ["t-sql", "tsql", "transact-sql"]),
        new("SQL", ["sql"]),
        new("PostgreSQL", ["postgresql", "postgres"]),
        new("MySQL", ["mysql"]),
        new("MongoDB", ["mongodb", "mongo"]),
        new("Redis", ["redis"]),
        new("Elasticsearch", ["elasticsearch", "opensearch"]),
        new("CQRS", ["cqrs", "mediatr"]),
        new("Clean Architecture", ["clean architecture", "ddd", "domain-driven design"]),
        new("Python", ["python"]),
        new("FastAPI", ["fastapi"]),
        new("Django", ["django"]),
        new("Flask", ["flask"]),
        new("Java", ["java"]),
        new("Spring Boot", ["spring boot", "spring"]),
        new("JavaScript", ["javascript", "es6"]),
        new("TypeScript", ["typescript"]),
        new("React", ["react", "reactjs", "next.js", "nextjs"]),
        new("Angular", ["angular"]),
        new("Vue", ["vue", "vuejs"]),
        new("Node.js", ["node.js", "nodejs"]),
        new("Go", ["go", "golang"]),
        new("Rust", ["rust"]),
        new("Ruby", ["ruby", "rails", "ruby on rails"]),
        new("PHP", ["php", "laravel"]),
        new("Swift", ["swift"]),
        new("Kotlin", ["kotlin"]),
        new("Flutter", ["flutter"]),
        new("React Native", ["react native"]),
        new("Docker", ["docker", "containers"]),
        new("Kubernetes", ["kubernetes", "k8s"]),
        new("Terraform", ["terraform"]),
        new("AWS", ["aws", "amazon web services"]),
        new("Azure", ["azure"]),
        new("GCP", ["gcp", "google cloud"]),
        new("Kafka", ["kafka"]),
        new("RabbitMQ", ["rabbitmq"]),
        new("GraphQL", ["graphql"]),
        new("REST", ["rest", "restful", "rest api"]),
        new("API", ["api", "web api"]),
        new("gRPC", ["grpc"]),
        new("Airflow", ["airflow"]),
        new("Spark", ["spark", "pyspark"]),
        new("Power BI", ["power bi", "powerbi"]),
        new("Machine Learning", ["machine learning", "ai/ml", "lightgbm", "scikit-learn"]),
        new("Data Science", ["data science"]),
        new("Linux", ["linux"]),
        new("Git", ["git"]),
        new("GitHub Actions", ["github actions"]),
        new("CI/CD", ["ci/cd", "cicd"]),
        new("xUnit", ["xunit", "nunit"]),
        new("HTML", ["html", "html5"]),
        new("CSS", ["css", "css3"]),
        new("Microservices", ["microservices", "microsservicos", "microsserviços"]),
        new("Prometheus", ["prometheus", "grafana", "opentelemetry"]),
        new("Jira", ["jira"])
    ];

    private static readonly Dictionary<string, string> AliasToCanonical = BuildAliasMap();

    private static readonly string[] RoleHints =
    [
        "software engineer", "engenheiro de software", "backend", "back-end",
        "frontend", "front-end", "full stack", "fullstack", "data engineer",
        "engenheiro de dados", "devops", "sre", "product manager", "qa engineer"
    ];

    [GeneratedRegex(@"[^\p{L}\p{N}#+./-]+")]
    private static partial Regex TokenCleanupRegex();

    private static Dictionary<string, string> BuildAliasMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Catalog)
        {
            map[Normalize(entry.Canonical)] = entry.Canonical;
            foreach (var alias in entry.Aliases)
                map[Normalize(alias)] = entry.Canonical;
        }
        return map;
    }

    public static string CanonicalizeSkill(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        var trimmed = raw.Trim();
        var norm = Normalize(trimmed);
        return AliasToCanonical.TryGetValue(norm, out var canonical) ? canonical : trimmed;
    }

    public static IReadOnlyList<string> DetectSkills(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return [];

        var normalized = Normalize(rawText);
        var detected = new List<string>();

        foreach (var entry in Catalog)
        {
            if (entry.Aliases.Any(alias => ContainsToken(normalized, Normalize(alias))))
                detected.Add(entry.Canonical);
        }

        return detected;
    }

    public static IReadOnlyList<string> SuggestRoles(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return [];

        var normalized = Normalize(rawText);
        return RoleHints
            .Where(hint => normalized.Contains(Normalize(hint), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static JobMatchEvaluation Evaluate(ApplicantProfile? profile, Job job, bool isApplied = false)
    {
        ArgumentNullException.ThrowIfNull(job);

        var profileSkillsRaw = SplitCsv(profile?.Skills);
        var profileSkills = profileSkillsRaw
            .Select(CanonicalizeSkill)
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var profileSkillSet = new HashSet<string>(profileSkills, StringComparer.OrdinalIgnoreCase);
        ExpandImpliedSkills(profileSkillSet);

        var jobSkills = job.Technologies
            .Select(CanonicalizeSkill)
            .Concat(DetectSkills($"{job.Title} {job.Location}"))
            .Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var searchableJob = Normalize(string.Join(' ', job.Title, job.Company, job.Location, string.Join(' ', job.Technologies)));

        var matchedSkills = new List<string>();
        foreach (var jobSkill in jobSkills)
        {
            if (profileSkillSet.Contains(jobSkill))
                matchedSkills.Add(jobSkill);
        }

        // Fallback para competências livres do perfil que apareçam no título/tags mas fora do catálogo
        foreach (var userSkill in profileSkills)
        {
            if (!matchedSkills.Contains(userSkill, StringComparer.OrdinalIgnoreCase) &&
                ContainsToken(searchableJob, Normalize(userSkill)))
            {
                matchedSkills.Add(userSkill);
            }
        }

        var missingSkills = jobSkills
            .Where(js => !profileSkillSet.Contains(js) && !matchedSkills.Contains(js, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var roles = SplitCsv(profile?.PreferredRoles);
        var matchedRoles = roles
            .Where(role => searchableJob.Contains(Normalize(role), StringComparison.OrdinalIgnoreCase))
            .ToList();

        var locations = SplitCsv(profile?.PreferredLocations);
        var isRemoteJob = searchableJob.Contains("remote", StringComparison.OrdinalIgnoreCase) ||
                          searchableJob.Contains("remoto", StringComparison.OrdinalIgnoreCase) ||
                          searchableJob.Contains("telecommute", StringComparison.OrdinalIgnoreCase);
        var locationMatch = (locations.Count > 0 && locations.Any(loc => searchableJob.Contains(Normalize(loc), StringComparison.OrdinalIgnoreCase)))
                            || (string.Equals(profile?.WorkMode, "remote", StringComparison.OrdinalIgnoreCase) && isRemoteJob);

        var score = ComputeScore(profileSkills.Count, jobSkills.Count, matchedSkills.Count, matchedRoles.Count > 0, locationMatch, profile, job);

        var reasons = new List<string>();
        if (matchedSkills.Count > 0)
            reasons.Add("Competências atendidas: " + string.Join(", ", matchedSkills));
        if (missingSkills.Count > 0)
            reasons.Add("Lacunas da vaga: " + string.Join(", ", missingSkills.Take(5)));
        if (matchedRoles.Count > 0)
            reasons.Add("Cargo alinhado: " + string.Join(", ", matchedRoles));
        if (locationMatch)
            reasons.Add("Localização/modalidade compatível");
        if (reasons.Count == 0 && score > 0)
            reasons.Add("Compatibilidade parcial por título e preferências");

        var kit = BuildApplicationKit(job, matchedSkills, missingSkills, matchedRoles, locationMatch, isApplied);

        return new JobMatchEvaluation(score, matchedSkills, missingSkills, reasons, kit);
    }

    private static int ComputeScore(
        int profileSkillCount,
        int jobSkillCount,
        int matchedSkillCount,
        bool hasRoleMatch,
        bool hasLocationMatch,
        ApplicantProfile? profile,
        Job job)
    {
        var score = 0;

        if (matchedSkillCount > 0)
        {
            var denom = jobSkillCount > 0
                ? Math.Max(1, Math.Min(jobSkillCount, Math.Max(profileSkillCount, 1)))
                : Math.Max(1, profileSkillCount);
            var jobCoverage = jobSkillCount > 0 ? (double)matchedSkillCount / jobSkillCount : (double)matchedSkillCount / denom;
            var profileCoverage = profileSkillCount > 0 ? (double)matchedSkillCount / profileSkillCount : jobCoverage;
            var blended = (jobCoverage * 0.65) + (profileCoverage * 0.35);
            score += (int)Math.Round(70d * Math.Min(1d, blended));
        }

        if (hasRoleMatch)
            score += 20;

        if (hasLocationMatch)
            score += 10;

        // Penalidade suave apenas quando a moeda coincide e o teto anual da vaga fica abaixo do mínimo pedido
        if (score > 0 &&
            profile?.MinimumSalary is > 0 &&
            job.HasSalary &&
            string.Equals(profile.SalaryCurrency, job.SalaryCurrency, StringComparison.OrdinalIgnoreCase))
        {
            var range = SalaryRange.FromJob(job);
            var ceiling = range?.AnnualMax ?? range?.AnnualMin;
            if (ceiling is not null && ceiling.Value < profile.MinimumSalary.Value)
                score = Math.Max(10, score - 15);
        }

        return Math.Clamp(score, 0, 100);
    }

    private static ApplicationKitDto BuildApplicationKit(
        Job job,
        IReadOnlyList<string> matchedSkills,
        IReadOnlyList<string> missingSkills,
        IReadOnlyList<string> matchedRoles,
        bool locationMatch,
        bool isApplied)
    {
        var highlights = new List<string>();
        if (matchedSkills.Count > 0)
            highlights.Add($"Destacar projetos e entregas reais com {string.Join(", ", matchedSkills.Take(5))}.");
        if (matchedRoles.Count > 0)
            highlights.Add($"Alinhar resumo do currículo ao título '{job.Title}' ({string.Join(", ", matchedRoles)}).");
        if (locationMatch)
            highlights.Add($"Confirmar disponibilidade para o modelo '{job.Location}'.");
        if (highlights.Count == 0)
            highlights.Add($"Mapear experiências transferíveis relevantes para '{job.Title}' na {job.Company}.");

        var gaps = missingSkills.Count > 0
            ? missingSkills.Take(6).Select(skill => $"Revisar fundamentos ou evidenciar experiência correlata em {skill}.").ToList()
            : new List<string> { "Nenhuma lacuna técnica explícita identificada entre os requisitos listados e o seu perfil." };

        var checklist = new List<string>
        {
            "Adaptar o topo do currículo priorizando apenas competências reais já comprovadas no perfil.",
            missingSkills.Count > 0
                ? $"Preparar resposta objetiva sobre como você atua ou aprende rápido em: {string.Join(", ", missingSkills.Take(3))}."
                : "Separar métricas concretas de impacto (performance, testes, produção) para o formulário.",
            isApplied
                ? "Candidatura já registrada no seu painel — acompanhe retornos e registre notas de entrevista."
                : $"Concluir o envio diretamente na página oficial ({job.Source}) e atualizar o status para 'Candidatei-me'."
        };

        return new ApplicationKitDto(highlights, gaps, checklist);
    }

    private static void ExpandImpliedSkills(HashSet<string> skills)
    {
        if (skills.Contains("SQL Server") || skills.Contains("T-SQL") || skills.Contains("PostgreSQL") || skills.Contains("MySQL"))
            skills.Add("SQL");
        if (skills.Contains("ASP.NET") || skills.Contains("Entity Framework"))
            skills.Add(".NET");
        if (skills.Contains("FastAPI") || skills.Contains("Django") || skills.Contains("Flask"))
            skills.Add("Python");
        if (skills.Contains("Spring Boot"))
            skills.Add("Java");
    }

    private static List<string> SplitCsv(string? csv) =>
        string.IsNullOrWhiteSpace(csv)
            ? []
            : csv.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var cleaned = TokenCleanupRegex().Replace(value.ToLowerInvariant(), " ");
        return Regex.Replace(cleaned, @"\s+", " ").Trim();
    }

    private static bool ContainsToken(string normalizedText, string normalizedToken)
    {
        if (string.IsNullOrEmpty(normalizedText) || string.IsNullOrEmpty(normalizedToken))
            return false;

        // Evita que ".net" case como "net" solto dentro de palavras ou "go" dentro de "google",
        // preservando símbolos técnicos como C#, .NET, T-SQL e CI/CD.
        var pattern = @"(?<![\p{L}\p{N}#+.])" + Regex.Escape(normalizedToken).Replace(@"\ ", @"\s+") + @"(?![\p{L}\p{N}#+])";
        return Regex.IsMatch(normalizedText, pattern, RegexOptions.IgnoreCase);
    }
}
