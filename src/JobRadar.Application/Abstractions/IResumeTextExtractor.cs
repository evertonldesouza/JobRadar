namespace JobRadar.Application.Abstractions;

public interface IResumeTextExtractor
{
    Task<string> ExtractTextAsync(Stream document, string fileName, CancellationToken cancellationToken = default);
}

public sealed class ResumeExtractionException(string message) : Exception(message);
