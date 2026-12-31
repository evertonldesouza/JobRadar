using System.Net;
using System.Text;
using JobRadar.Application.Abstractions;
using JobRadar.Application.Common;

namespace JobRadar.Infrastructure.Services;

/// <summary>
/// Busca e interpreta uma vaga externa pública com proteção anti-SSRF (validação de esquema,
/// resolução DNS contra IPs privados/loopback/metadata, bloqueio de redirect inseguro e teto de 512 KB).
/// </summary>
public sealed class ExternalJobImporter : IExternalJobImporter
{
    private const int MaxRedirects = 3;
    private const int MaxResponseBytes = 512 * 1024;
    private readonly HttpClient _httpClient;

    public ExternalJobImporter(HttpClient httpClient)
    {
        _httpClient = httpClient;
        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "JobRadar/1.0 (+https://github.com/evertonldesouza/JobRadar)");
    }

    public async Task<ExternalJobFetchResult> FetchJobFromUrlAsync(string url, CancellationToken cancellationToken = default)
    {
        var initialCheck = ExternalUrlGuard.Validate(url);
        if (!initialCheck.IsValid || initialCheck.CanonicalUri is null)
            return new ExternalJobFetchResult(null, initialCheck.ErrorMessage ?? "URL inválida.", IsValidationError: true);

        var currentUri = initialCheck.CanonicalUri;

        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!await HasOnlyPublicDnsAddressesAsync(currentUri.DnsSafeHost, cancellationToken))
                return new ExternalJobFetchResult(null, "O domínio informado não aponta para um endereço público seguro.", IsValidationError: true);

            using var request = new HttpRequestMessage(HttpMethod.Get, currentUri);
            request.Headers.Accept.ParseAdd("text/html,application/xhtml+xml,application/json;q=0.9,*/*;q=0.5");

            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new ExternalJobFetchResult(null, "Tempo esgotado ao consultar a página da vaga.");
            }
            catch (HttpRequestException)
            {
                return new ExternalJobFetchResult(null, "Não foi possível conectar à página da vaga informada.");
            }

            using (response)
            {
                if (IsRedirect(response.StatusCode) && response.Headers.Location is not null)
                {
                    var nextTarget = response.Headers.Location.IsAbsoluteUri
                        ? response.Headers.Location
                        : new Uri(currentUri, response.Headers.Location);

                    var redirectCheck = ExternalUrlGuard.Validate(nextTarget.ToString());
                    if (!redirectCheck.IsValid || redirectCheck.CanonicalUri is null)
                        return new ExternalJobFetchResult(null, "Redirecionamento bloqueado por política de segurança (HTTPS público obrigatório).", IsValidationError: true);

                    currentUri = redirectCheck.CanonicalUri;
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                    return new ExternalJobFetchResult(null, $"A página da vaga respondeu com status {(int)response.StatusCode}.");

                var html = await ReadBoundedTextAsync(response, cancellationToken);
                var parsed = JobPostingParser.TryParseHtml(html, initialCheck.CanonicalUri.ToString());
                if (parsed is null)
                    return new ExternalJobFetchResult(null, "Não encontramos metadados públicos de vaga (JobPosting/OpenGraph) nesta URL.");

                return new ExternalJobFetchResult(parsed);
            }
        }

        return new ExternalJobFetchResult(null, "Número máximo de redirecionamentos excedido.");
    }

    private static bool IsRedirect(HttpStatusCode code) =>
        code is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private static async Task<bool> HasOnlyPublicDnsAddressesAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out var literalIp))
            return !ExternalUrlGuard.IsForbiddenIp(literalIp);

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            return addresses.Length > 0 && addresses.All(ip => !ExternalUrlGuard.IsForbiddenIp(ip));
        }
        catch
        {
            return false;
        }
    }

    private static async Task<string> ReadBoundedTextAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[8192];
        using var ms = new MemoryStream();
        var total = 0;

        while (total < MaxResponseBytes)
        {
            var toRead = Math.Min(buffer.Length, MaxResponseBytes - total);
            var read = await stream.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken);
            if (read == 0)
                break;
            ms.Write(buffer, 0, read);
            total += read;
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
