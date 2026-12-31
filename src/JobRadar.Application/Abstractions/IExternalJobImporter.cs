using JobRadar.Domain.Entities;

namespace JobRadar.Application.Abstractions;

public sealed record ExternalJobFetchResult(
    Job? Job,
    string? ErrorMessage = null,
    bool IsValidationError = false);

public interface IExternalJobImporter
{
    Task<ExternalJobFetchResult> FetchJobFromUrlAsync(string url, CancellationToken cancellationToken = default);
}
