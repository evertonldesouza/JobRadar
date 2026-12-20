namespace JobRadar.Domain.Entities;

/// <summary>Registro de candidatura criado com autorização explícita da pessoa usuária.</summary>
public class JobApplication
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid JobId { get; private set; }
    public string Status { get; private set; } = "planned";
    public string? Notes { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    protected JobApplication() { }
    public static JobApplication Create(Guid userId, Guid jobId) => new()
    {
        Id = Guid.NewGuid(), UserId = userId, JobId = jobId,
        Status = "planned", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow
    };

    public void Update(string status, string? notes)
    {
        var normalized = status.Trim().ToLowerInvariant();
        if (normalized is not ("planned" or "applied" or "interview" or "rejected" or "offer" or "withdrawn"))
            throw new ArgumentException("Status de candidatura inválido.", nameof(status));
        Status = normalized;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()[..Math.Min(notes.Trim().Length, 2000)];
        UpdatedAt = DateTime.UtcNow;
    }
}
