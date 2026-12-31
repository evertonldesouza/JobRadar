using System.Net;
using System.Net.Sockets;

namespace JobRadar.Application.Common;

public sealed record ExternalUrlValidationResult(bool IsValid, Uri? CanonicalUri, string? ErrorMessage);

/// <summary>
/// Validação determinística e proteção anti-SSRF para URLs externas de vagas.
/// Aceita estritamente HTTPS público, bloqueia credenciais embutidas, hosts internos
/// e faixas IP privadas/loopback/link-local/metadata cloud, além de normalizar parâmetros de tracking.
/// </summary>
public static class ExternalUrlGuard
{
    private static readonly HashSet<string> TrackingParams = new(StringComparer.OrdinalIgnoreCase)
    {
        "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content", "utm_id",
        "fbclid", "gclid", "dclid", "msclkid", "mc_cid", "mc_eid", "_hsenc", "_hsmi",
        "trk", "refId", "trackingId"
    };

    public static ExternalUrlValidationResult Validate(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return new(false, null, "Informe a URL pública da vaga.");

        var trimmed = rawUrl.Trim();
        if (trimmed.Length > 2048)
            return new(false, null, "A URL excede o tamanho máximo permitido (2048 caracteres).");

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return new(false, null, "Formato de URL inválido.");

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return new(false, null, "Apenas URLs públicas com HTTPS são permitidas.");

        if (!string.IsNullOrEmpty(uri.UserInfo))
            return new(false, null, "URLs com credenciais embutidas não são permitidas.");

        if (!uri.IsDefaultPort && uri.Port != 443)
            return new(false, null, "Apenas a porta padrão HTTPS (443) é permitida.");

        var host = uri.DnsSafeHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(host) ||
            host is "localhost" ||
            host.EndsWith(".localhost", StringComparison.Ordinal) ||
            host.EndsWith(".local", StringComparison.Ordinal) ||
            host.EndsWith(".internal", StringComparison.Ordinal))
        {
            return new(false, null, "Hosts locais ou internos não são permitidos.");
        }

        if (IPAddress.TryParse(host, out var ipAddress))
        {
            if (IsForbiddenIp(ipAddress))
                return new(false, null, "Endereços IP privados, loopback ou reservados não são permitidos.");
        }
        else if (!host.Contains('.', StringComparison.Ordinal))
        {
            return new(false, null, "O domínio informado não é um host público válido.");
        }

        var canonical = Canonicalize(uri);
        return new(true, canonical, null);
    }

    public static bool IsForbiddenIp(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (IPAddress.IsLoopback(address))
            return true;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            // 0.0.0.0/8 (unspecified), 10.0.0.0/8 (RFC1918), 100.64.0.0/10 (CGNAT),
            // 127.0.0.0/8 (loopback), 169.254.0.0/16 (link-local / cloud metadata),
            // 172.16.0.0/12 (RFC1918), 192.0.0.0/24, 192.168.0.0/16 (RFC1918),
            // 198.18.0.0/15 (benchmark), 224.0.0.0/4+ (multicast & reserved)
            return b[0] == 0
                || b[0] == 10
                || (b[0] == 100 && b[1] is >= 64 and <= 127)
                || b[0] == 127
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 198 && b[1] is 18 or 19)
                || b[0] >= 224;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6Any) ||
                address.Equals(IPAddress.IPv6None) ||
                address.IsIPv6LinkLocal ||
                address.IsIPv6SiteLocal ||
                address.IsIPv6Multicast ||
                address.IsIPv6Teredo)
            {
                return true;
            }

            var b = address.GetAddressBytes();
            // fc00::/7 (Unique Local Address)
            if ((b[0] & 0xFE) == 0xFC)
                return true;
        }

        return false;
    }

    private static Uri Canonicalize(Uri uri)
    {
        var builder = new UriBuilder(uri)
        {
            Fragment = string.Empty
        };

        if (builder.Path.Length > 1 && builder.Path.EndsWith('/'))
            builder.Path = builder.Path.TrimEnd('/');

        if (!string.IsNullOrEmpty(uri.Query))
        {
            var rawPairs = uri.Query.TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries);
            var kept = new List<string>();

            foreach (var pair in rawPairs)
            {
                var eq = pair.IndexOf('=');
                var key = Uri.UnescapeDataString(eq >= 0 ? pair[..eq] : pair).Trim();
                if (string.IsNullOrEmpty(key) ||
                    key.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) ||
                    TrackingParams.Contains(key))
                {
                    continue;
                }

                kept.Add(pair);
            }

            builder.Query = kept.Count > 0 ? string.Join('&', kept) : string.Empty;
        }

        return builder.Uri;
    }
}
