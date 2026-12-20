using JobRadar.Domain.Entities;

namespace JobRadar.Tests.Domain;

public class CareerDomainTests
{
    [Fact]
    public void ApplicantProfile_CreatesNormalizedPreferences()
    {
        var profile = ApplicantProfile.Create(Guid.NewGuid(), " Backend Dev ", ["C#", "c#", " .NET "],
            ["Software Engineer"], ["Remote"], "REMOTE", "full-time", 80000, "usd");

        Assert.Equal("Backend Dev", profile.Headline);
        Assert.Equal("C#, .NET", profile.Skills);
        Assert.Equal("remote", profile.WorkMode);
        Assert.Equal("USD", profile.SalaryCurrency);
    }

    [Fact]
    public void ApplicantProfile_RejectsUnknownWorkModeToAny()
    {
        var profile = ApplicantProfile.Create(Guid.NewGuid(), null, [], [], [], "everywhere", "full-time", null, "USD");
        Assert.Equal("any", profile.WorkMode);
    }

    [Fact]
    public void JobApplication_UpdatesStatusAndNotes()
    {
        var application = JobApplication.Create(Guid.NewGuid(), Guid.NewGuid());
        application.Update("interview", " Conversa com RH ");
        Assert.Equal("interview", application.Status);
        Assert.Equal("Conversa com RH", application.Notes);
    }

    [Fact]
    public void JobApplication_RejectsUnknownStatus()
    {
        var application = JobApplication.Create(Guid.NewGuid(), Guid.NewGuid());
        Assert.Throws<ArgumentException>(() => application.Update("sent", null));
    }
}
