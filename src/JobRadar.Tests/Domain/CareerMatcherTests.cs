using JobRadar.Application.Common;
using JobRadar.Domain.Entities;
using JobRadar.Domain.ValueObjects;

namespace JobRadar.Tests.Domain;

public sealed class CareerMatcherTests
{
    [Fact]
    public void DetectSkills_NormalizesEnterpriseAliases_IncludingTSqlSqlServerAndEfCore()
    {
        const string text = "Atuação com CSharp, ASP.NET Core, T-SQL no MS SQL Server, EF Core, CQRS, MediatR e GitHub Actions.";

        var skills = CareerMatcher.DetectSkills(text);

        Assert.Contains("C#", skills);
        Assert.Contains("ASP.NET", skills);
        Assert.Contains("T-SQL", skills);
        Assert.Contains("SQL Server", skills);
        Assert.Contains("Entity Framework", skills);
        Assert.Contains("CQRS", skills);
        Assert.Contains("GitHub Actions", skills);
    }

    [Fact]
    public void Evaluate_ComputesMatchedSkills_MissingGapSkills_AndApplicationKit()
    {
        var profile = ApplicantProfile.Create(
            Guid.NewGuid(),
            headline: "Desenvolvedor Backend .NET & SQL Server",
            skills: ["C#", ".NET", "SQL Server", "Docker"],
            roles: ["Backend Engineer"],
            locations: ["Remote"],
            workMode: "remote",
            employmentType: "full-time",
            minimumSalary: 100000,
            salaryCurrency: "USD");

        var job = Job.Create(
            title: "Senior .NET Backend Engineer",
            company: "FinCore",
            location: "Remote",
            url: "https://jobs.ashbyhq.com/fincore/123",
            publishedAt: DateTime.UtcNow,
            technologies: ["C#", ".NET", "SQL Server", "Kubernetes", "Kafka"],
            source: "Ashby",
            salary: new SalaryRange(120000, 150000, "USD", SalaryPeriod.Year));

        var eval = CareerMatcher.Evaluate(profile, job);

        Assert.True(eval.Score >= 60);
        Assert.Contains("C#", eval.MatchedSkills);
        Assert.Contains("SQL Server", eval.MatchedSkills);
        Assert.Contains("Kubernetes", eval.MissingSkills);
        Assert.Contains("Kafka", eval.MissingSkills);
        Assert.DoesNotContain("C#", eval.MissingSkills);
        Assert.NotEmpty(eval.ApplicationKit.Highlights);
        Assert.NotEmpty(eval.ApplicationKit.GapsToReview);
        Assert.NotEmpty(eval.ApplicationKit.Checklist);
    }
}
