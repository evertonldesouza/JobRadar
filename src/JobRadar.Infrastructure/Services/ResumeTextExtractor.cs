using JobRadar.Application.Abstractions;

namespace JobRadar.Infrastructure.Services;

/// <summary>Extracts readable text from bounded resume documents for immediate analysis only.</summary>
public sealed class ResumeTextExtractor : IResumeTextExtractor
{
    public Task<string> ExtractTextAsync(Stream document, string fileName, CancellationToken cancellationToken = default) =>
        throw new ResumeExtractionException("Extração do formato solicitado ainda não está disponível.");
}
