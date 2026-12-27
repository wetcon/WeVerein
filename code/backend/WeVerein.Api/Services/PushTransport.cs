using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.AspNetCore.DataProtection;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Unterscheidet Annahme, Wiederholung und endgültige Ablehnung.</summary>
public enum PushResult { Accepted, Retry, Invalid, Failed }

/// <summary>Übermittelt ausschließlich neutrale Anlässe oder simuliert den Transport im Test.</summary>
public sealed class PushTransport : IDisposable
{
    private readonly HttpClient http;
    private readonly IDataProtector protector;
    private readonly VapidAuthentication? authentication;
    public bool Simulated { get; }
    public bool Enabled => Simulated || authentication != null;
    public string? PublicKey => authentication?.PublicKey;
    public ConcurrentDictionary<Guid, ConcurrentQueue<PushResult>> Responses { get; } = new();
    public ConcurrentQueue<(Guid Job, Guid Device, DateTimeOffset Time, int Attempt, PushResult Result)> Attempts { get; } = new();

    /// <summary>Prüft die Betriebsart vor dem Start und hält den privaten Schlüssel ausschließlich im Backend.</summary>
    public PushTransport(IConfiguration config, IHostEnvironment environment, IDataProtectionProvider provider, HttpMessageHandler? handler = null)
    {
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10) };
        protector = provider.CreateProtector("WeVerein.PushSubscription.v1");
        var mode = config["WebPush:Mode"] ?? "WebPush";
        Simulated = mode == "Simulation";
        if (Simulated && (environment.IsDevelopment() || environment.IsEnvironment("Testing"))) return;
        if (mode != "WebPush") throw new InvalidOperationException("WebPush:Mode ungültig. Simulation ist nur in Development und Testing erlaubt.");
        var key = config["WebPush:PublicKey"];
        var secret = config["WebPush:PrivateKey"];
        var subject = config["WebPush:Subject"];
        if (string.IsNullOrWhiteSpace(key) && string.IsNullOrWhiteSpace(secret) && string.IsNullOrWhiteSpace(subject)) return;
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(secret) || !Uri.TryCreate(subject, UriKind.Absolute, out var uri) || uri.Scheme is not ("mailto" or "https"))
            throw new InvalidOperationException("WebPush benötigt PublicKey, PrivateKey und Subject (mailto: oder https:).");
        authentication = new VapidAuthentication(key, secret) { Subject = subject };
    }

    /// <summary>Begrenzt ausgehende Verbindungen auf bekannte Push-Dienste ohne Weiterleitungen.</summary>
    public static bool Supported(string endpoint) => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo == "" && uri.Fragment == "" && uri.AbsolutePath.Length > 1 &&
        (uri.IdnHost is "fcm.googleapis.com" or "updates.push.services.mozilla.com" or "web.push.apple.com" ||
         uri.IdnHost.EndsWith(".notify.windows.com", StringComparison.OrdinalIgnoreCase) ||
         uri.IdnHost.EndsWith(".push.apple.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>Schützt Endpunkt und Schlüssel mit dem Schlüsselbund der Installation.</summary>
    public string Protect(PushSubscription subscription) => protector.Protect(JsonSerializer.Serialize(subscription));

    /// <summary>Sendet mit befristeter Gültigkeit und gibt keine Dienstantworten oder Endpunkte an Protokolle weiter.</summary>
    public async Task<PushResult> SendAsync(PushDevice device, EventNotice? notice, Guid job, int attempt, DateTimeOffset now, CancellationToken ct)
    {
        if (!Enabled || device.Simulated != Simulated) return PushResult.Failed;
        if (Simulated)
        {
            var result = Responses.TryGetValue(device.PushDeviceId, out var queue) && queue.TryDequeue(out var next) ? next : PushResult.Accepted;
            Attempts.Enqueue((job, device.PushDeviceId, now, attempt, result));
            return result;
        }
        try
        {
            var target = JsonSerializer.Deserialize<PushSubscription>(protector.Unprotect(device.ProtectedSubscription))!;
            if (!Supported(target.Endpoint)) return PushResult.Invalid;
            var message = new PushMessage(JsonSerializer.Serialize(new { id = notice?.EventNoticeId, kind = notice?.Kind }))
            { TimeToLive = notice == null ? 60 : Math.Max(0, (int)(notice.ExpiresAt - now).TotalSeconds) };
            var client = new PushServiceClient(http);
            await client.RequestPushMessageDeliveryAsync(target, message, authentication, VapidAuthenticationScheme.Vapid, ct);
            return PushResult.Accepted;
        }
        catch (PushServiceClientException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) { return PushResult.Invalid; }
        catch (PushServiceClientException e) when ((int)e.StatusCode >= 500 || e.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout) { return PushResult.Retry; }
        catch (HttpRequestException) { return PushResult.Retry; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return PushResult.Retry; }
        catch (Exception) when (!ct.IsCancellationRequested) { return PushResult.Failed; }
    }

    /// <summary>Gibt Schlüsselmaterial und Netzwerkressourcen beim Herunterfahren frei.</summary>
    public void Dispose() { authentication?.Dispose(); http.Dispose(); }
}
