using System.Net;
using System.Text;
using JobRadar.Infrastructure.Sources;
using Microsoft.Extensions.Configuration;

namespace JobRadar.Tests.Infrastructure;

public sealed class AtsSourcesTests
{
    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private static IConfiguration BuildConfig(string key, params string[] slugs)
    {
        var entries = slugs.Select((slug, idx) => new KeyValuePair<string, string?>($"{key}:{idx}", slug));
        return new ConfigurationBuilder().AddInMemoryCollection(entries).Build();
    }

    [Fact]
    public async Task GreenhouseSource_ParsesPublicBoardJobsAndExtractsSkills()
    {
        const string payload = """
            {
              "jobs": [
                {
                  "id": 9911,
                  "title": "Staff Backend Engineer (.NET)",
                  "absolute_url": "https://boards.greenhouse.io/stripe/jobs/9911",
                  "updated_at": "2026-12-28T15:30:00Z",
                  "location": { "name": "Remote - Brazil" },
                  "content": "&lt;p&gt;Build APIs with C#, .NET, PostgreSQL and Docker.&lt;/p&gt;"
                }
              ]
            }
            """;

        using var client = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        }));

        var source = new GreenhouseSource(client, BuildConfig("AtsSources:Greenhouse", "stripe"));
        var jobs = (await source.FetchJobsAsync()).ToList();

        var job = Assert.Single(jobs);
        Assert.Equal("Greenhouse", job.Source);
        Assert.Equal("Staff Backend Engineer (.NET)", job.Title);
        Assert.Equal("stripe", job.Company, ignoreCase: true);
        Assert.Equal("Remote - Brazil", job.Location);
        Assert.Contains("C#", job.Technologies, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("PostgreSQL", job.Technologies, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LeverSource_ParsesPostingsAndStructuredSalaryRange()
    {
        const string payload = """
            [
              {
                "id": "abc-123",
                "text": "Senior Backend Developer",
                "hostedUrl": "https://jobs.lever.co/neon/abc-123",
                "createdAt": 1767000000000,
                "descriptionPlain": "Experience with C#, ASP.NET Core, SQL Server and Redis.",
                "categories": {
                  "location": "São Paulo, Brazil",
                  "team": "Core Platform"
                },
                "workplaceType": "remote",
                "salaryRange": {
                  "min": 18000,
                  "max": 24000,
                  "currency": "BRL",
                  "interval": "per-month-salary"
                }
              }
            ]
            """;

        using var client = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        }));

        var source = new LeverSource(client, BuildConfig("AtsSources:Lever", "neon"));
        var jobs = (await source.FetchJobsAsync()).ToList();

        var job = Assert.Single(jobs);
        Assert.Equal("Lever", job.Source);
        Assert.Equal("Senior Backend Developer", job.Title);
        Assert.Equal(18000m, job.SalaryMin);
        Assert.Equal(24000m, job.SalaryMax);
        Assert.Equal("BRL", job.SalaryCurrency);
        Assert.Equal("month", job.SalaryPeriod);
        Assert.Contains("SQL Server", job.Technologies, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AshbySource_ParsesJobBoardAndStructuredCompensation()
    {
        const string payload = """
            {
              "jobs": [
                {
                  "title": "Backend Software Engineer",
                  "location": "Remote",
                  "isRemote": true,
                  "publishedAt": "2026-12-29T12:00:00Z",
                  "jobUrl": "https://jobs.ashbyhq.com/linear/job-1",
                  "descriptionPlain": "Work with TypeScript, Python, FastAPI, PostgreSQL and Docker.",
                  "compensation": {
                    "summaryComponents": [
                      {
                        "compensationType": "Salary",
                        "interval": "1 YEAR",
                        "currencyCode": "USD",
                        "minValue": 140000,
                        "maxValue": 175000
                      }
                    ]
                  }
                }
              ]
            }
            """;

        using var client = new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        }));

        var source = new AshbySource(client, BuildConfig("AtsSources:Ashby", "linear"));
        var jobs = (await source.FetchJobsAsync()).ToList();

        var job = Assert.Single(jobs);
        Assert.Equal("Ashby", job.Source);
        Assert.Equal(140000m, job.SalaryMin);
        Assert.Equal(175000m, job.SalaryMax);
        Assert.Equal("USD", job.SalaryCurrency);
        Assert.Equal("year", job.SalaryPeriod);
        Assert.Contains("FastAPI", job.Technologies, StringComparer.OrdinalIgnoreCase);
    }
}
