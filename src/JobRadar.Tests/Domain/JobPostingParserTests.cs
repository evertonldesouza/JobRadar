using JobRadar.Application.Common;

namespace JobRadar.Tests.Domain;

public sealed class JobPostingParserTests
{
    [Fact]
    public void TryParseHtml_ExtractsStructuredSchemaOrgJobPosting_UsedByGupyAndCareerPages()
    {
        const string html = """
            <!doctype html>
            <html lang="pt-BR">
            <head>
              <title>Vaga | Portal</title>
              <script type="application/ld+json">
              {
                "@context": "https://schema.org",
                "@type": "JobPosting",
                "title": "Engenheiro Backend .NET Sênior",
                "datePosted": "2026-12-20T10:00:00Z",
                "jobLocationType": "TELECOMMUTE",
                "hiringOrganization": {
                  "@type": "Organization",
                  "name": "AgroTech Brasil"
                },
                "baseSalary": {
                  "@type": "MonetaryAmount",
                  "currency": "BRL",
                  "value": {
                    "@type": "QuantitativeValue",
                    "minValue": 14000,
                    "maxValue": 18000,
                    "unitText": "MONTH"
                  }
                },
                "description": "<p>Buscamos especialista em C#, ASP.NET Core, SQL Server (T-SQL), Docker e Kubernetes.</p>"
              }
              </script>
            </head>
            <body></body>
            </html>
            """;

        var job = JobPostingParser.TryParseHtml(html, "https://agrotech.gupy.io/jobs/12345");

        Assert.NotNull(job);
        Assert.Equal("Engenheiro Backend .NET Sênior", job!.Title);
        Assert.Equal("AgroTech Brasil", job.Company);
        Assert.Equal("Remote", job.Location);
        Assert.Equal("Gupy", job.Source);
        Assert.Equal(14000m, job.SalaryMin);
        Assert.Equal(18000m, job.SalaryMax);
        Assert.Equal("BRL", job.SalaryCurrency);
        Assert.Equal("month", job.SalaryPeriod);
        Assert.Contains("C#", job.Technologies, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("SQL Server", job.Technologies, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Kubernetes", job.Technologies, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void TryParseHtml_FallsBackToOpenGraphMeta_WhenJsonLdIsAbsent()
    {
        const string html = """
            <html>
            <head>
              <meta property="og:title" content="Senior Backend Engineer (C# / PostgreSQL)" />
              <meta property="og:site_name" content="CloudPayments" />
              <meta name="description" content="Remote role working with .NET, PostgreSQL, Docker and Redis. Salary $120k - $150k." />
            </head>
            <body></body>
            </html>
            """;

        var job = JobPostingParser.TryParseHtml(html, "https://careers.cloudpayments.example/jobs/senior-dotnet");

        Assert.NotNull(job);
        Assert.Equal("Senior Backend Engineer (C# / PostgreSQL)", job!.Title);
        Assert.Equal("CloudPayments", job.Company);
        Assert.Contains("PostgreSQL", job.Technologies, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("Redis", job.Technologies, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(120000m, job.SalaryMin);
        Assert.Equal(150000m, job.SalaryMax);
        Assert.Equal("USD", job.SalaryCurrency);
    }

    [Fact]
    public void TryParseHtml_ReturnsNull_WhenPageHasNoValidJobTitle()
    {
        const string html = "<html><head><title>   </title></head><body>404 Not Found</body></html>";
        Assert.Null(JobPostingParser.TryParseHtml(html, "https://careers.example.com/missing"));
    }
}
