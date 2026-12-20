using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace JobRadar.Tests.Integration;

public sealed class CareerApiTests : IClassFixture<JobRadarApiFactory>
{
    private readonly JobRadarApiFactory _factory;
    private readonly HttpClient _client;

    public CareerApiTests(JobRadarApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        factory.Seed();
    }

    private async Task AuthenticateAsync()
    {
        var response = await _client.PostAsJsonAsync("/api/Auth/register", new
        {
            name = "Candidata teste",
            email = $"career-{Guid.NewGuid():N}@example.com",
            password = "senha-forte-123"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", body.RootElement.GetProperty("token").GetString());
    }

    [Fact]
    public async Task CareerProfile_RequiresAuthentication()
    {
        var response = await _client.GetAsync("/api/career/profile");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CareerProfile_CanBeSavedAndReadBack()
    {
        await AuthenticateAsync();
        var saved = await _client.PutAsJsonAsync("/api/career/profile", new
        {
            headline = "Desenvolvedora .NET",
            skills = new[] { "C#", ".NET", "PostgreSQL" },
            preferredRoles = new[] { "Backend Developer" },
            preferredLocations = new[] { "Remote" },
            workMode = "remote",
            employmentType = "full-time",
            minimumSalary = 80000,
            salaryCurrency = "USD"
        });

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var savedJson = JsonDocument.Parse(await saved.Content.ReadAsStringAsync());
        Assert.Equal("Desenvolvedora .NET", savedJson.RootElement.GetProperty("headline").GetString());
        Assert.Contains("C#", savedJson.RootElement.GetProperty("skills").EnumerateArray().Select(x => x.GetString()));

        var read = await _client.GetAsync("/api/career/profile");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var readJson = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        Assert.Equal("remote", readJson.RootElement.GetProperty("workMode").GetString());
    }

    [Fact]
    public async Task ResumeAnalysis_ExtractsSkillsWithoutReturningRawResume()
    {
        await AuthenticateAsync();
        const string resume = "Experiência profissional: Desenvolvedora backend com C#, .NET, PostgreSQL e Docker.";
        var response = await _client.PostAsJsonAsync("/api/career/resume/analyze", new { text = resume });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(content);
        var detected = json.RootElement.GetProperty("detectedSkills").EnumerateArray().Select(x => x.GetString()).ToArray();
        Assert.Contains("C#", detected);
        Assert.Contains(".NET", detected);
        Assert.False(json.RootElement.GetProperty("resumeStored").GetBoolean());
        Assert.DoesNotContain(resume, content);
    }

    [Fact]
    public async Task Matches_ExplainsWhySeededDotNetJobWasRecommended()
    {
        await AuthenticateAsync();
        var profile = await _client.PutAsJsonAsync("/api/career/profile", new
        {
            headline = "Backend .NET",
            skills = new[] { "C#", ".NET", "SQL" },
            preferredRoles = new[] { "Developer" },
            preferredLocations = Array.Empty<string>(),
            workMode = "any",
            employmentType = "any",
            minimumSalary = (int?)null,
            salaryCurrency = "USD"
        });
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        var response = await _client.GetAsync("/api/career/matches?limit=10");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var matches = json.RootElement.GetProperty("matches").EnumerateArray().ToList();
        var dotnet = Assert.Single(matches, x => x.GetProperty("title").GetString() == ".NET Developer");
        Assert.True(dotnet.GetProperty("score").GetInt32() > 0);
        Assert.NotEmpty(dotnet.GetProperty("reasons").EnumerateArray());
    }

    [Fact]
    public async Task ResumeUpload_AnalyzesSupportedTextFileWithoutReturningRawText()
    {
        await AuthenticateAsync();
        const string resume = "Resume secret words: C# .NET Docker backend developer";
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(resume), "file", "resume.txt");

        var response = await _client.PostAsync("/api/career/resume/upload", form);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("C#", body);
        Assert.DoesNotContain(resume, body);
    }

    [Fact]
    public async Task ResumeUpload_RejectsUnsupportedFileExtension()
    {
        await AuthenticateAsync();
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("resume content"), "file", "resume.doc");

        var response = await _client.PostAsync("/api/career/resume/upload", form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ApplicationTracking_RecordsAndUpdatesStatusWithoutClaimingSubmission()
    {
        await AuthenticateAsync();
        var jobId = _factory.SeededJobId;
        var created = await _client.PostAsync($"/api/career/applications/{jobId}", null);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var responseBody = await created.Content.ReadAsStringAsync();
        Assert.Contains("ainda não foi enviada", responseBody);
        using var json = JsonDocument.Parse(responseBody);
        var applicationId = json.RootElement.GetProperty("application").GetProperty("id").GetGuid();

        var updated = await _client.PutAsJsonAsync($"/api/career/applications/{applicationId}", new
        {
            status = "applied",
            notes = "Enviei pelo portal da empresa"
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        using var updatedJson = JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
        Assert.Equal("applied", updatedJson.RootElement.GetProperty("status").GetString());

        var list = await _client.GetAsync("/api/career/applications");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Single(listJson.RootElement.EnumerateArray());
    }
}
