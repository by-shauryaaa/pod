using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AgyPet.Modules.CaptivePortal;

public enum ProbeStatus
{
    Online,
    Portal,
    Fallback
}

public sealed record PortalProbeResult(ProbeStatus Status, Uri PortalUrl)
{
    public static PortalProbeResult Online(Uri? probeUri = null) =>
        new(ProbeStatus.Online, probeUri ?? PortalUrlRules.ProbeUri);

    public static PortalProbeResult Portal(Uri portalUri) =>
        new(ProbeStatus.Portal, portalUri);

    public static PortalProbeResult Fallback(Uri? fallbackUri = null) =>
        new(ProbeStatus.Fallback, fallbackUri ?? PortalUrlRules.FallbackUri);
}

public sealed class PortalProbe : IDisposable
{
    public const string ExpectedBody = "Microsoft Connect Test";
    private const int MaxBodyBytes = 4096;

    private readonly HttpClient _client;

    public PortalProbe(HttpMessageHandler? handler = null)
    {
        if (handler != null)
        {
            _client = new HttpClient(handler, disposeHandler: false)
            {
                Timeout = TimeSpan.FromSeconds(5)
            };
        }
        else
        {
            var socketsHandler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                ConnectTimeout = TimeSpan.FromSeconds(3)
            };
            _client = new HttpClient(socketsHandler, disposeHandler: true)
            {
                Timeout = TimeSpan.FromSeconds(5)
            };
        }
    }

    public async Task<PortalProbeResult> ProbeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, PortalUrlRules.ProbeUri);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

            int statusCode = (int)response.StatusCode;

            // Redirects: 301, 302, 303, 307, 308
            if (statusCode is 301 or 302 or 303 or 307 or 308)
            {
                var location = response.Headers.Location;
                string? locationStr = location?.OriginalString;

                if (!string.IsNullOrEmpty(locationStr) &&
                    PortalUrlRules.TrySanitize(locationStr, PortalUrlRules.ProbeUri, out var portalUri))
                {
                    return PortalProbeResult.Portal(portalUri);
                }

                return PortalProbeResult.Fallback();
            }

            // 511 Network Authentication Required
            if (statusCode == 511)
            {
                return PortalProbeResult.Fallback();
            }

            // 200 OK
            if (statusCode == 200)
            {
                string body = await ReadCappedBodyAsync(response.Content, cancellationToken).ConfigureAwait(false);
                if (string.Equals(body.Trim(), ExpectedBody, StringComparison.Ordinal))
                {
                    return PortalProbeResult.Online();
                }

                return PortalProbeResult.Fallback();
            }

            // Any other status code
            return PortalProbeResult.Fallback();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Timeout, network failure, connection refused, or parsing error -> Fallback
            return PortalProbeResult.Fallback();
        }
    }

    private static async Task<string> ReadCappedBodyAsync(HttpContent content, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            byte[] buffer = new byte[MaxBodyBytes];
            int totalRead = 0;
            while (totalRead < MaxBodyBytes)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(totalRead, MaxBodyBytes - totalRead), cancellationToken).ConfigureAwait(false);
                if (read == 0) break;
                totalRead += read;
            }
            return Encoding.UTF8.GetString(buffer, 0, totalRead);
        }
        catch
        {
            return string.Empty;
        }
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
