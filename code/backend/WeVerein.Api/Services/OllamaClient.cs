using System.Net.Http.Json;
using System.Text.Json;

namespace WeVerein.Api.Services;

/// <summary>Beschreibt eine Chatnachricht, die an das lokale Ollama-Modell übergeben wird.</summary>
public sealed record OllamaChatMessage(string Role, string Content);

/// <summary>Kapselt alle Aufrufe an den lokalen Ollama-Dienst und erlaubt in Tests einen Austausch.</summary>
public interface IOllamaClient
{
    /// <summary>Prüft, ob der Dienst erreichbar ist und Modell sowie Embedding-Modell vorhanden sind.</summary>
    Task<bool> CheckModelsAsync(string baseUrl, string model, string embeddingModel, CancellationToken cancellationToken);

    /// <summary>Fragt das Modell mit dem übergebenen Nachrichtenverlauf um eine Antwort.</summary>
    Task<string> ChatAsync(string baseUrl, string model, IReadOnlyList<OllamaChatMessage> messages, CancellationToken cancellationToken);

    /// <summary>Erzeugt ein Embedding für einen Text über das konfigurierte lokale Modell.</summary>
    Task<float[]> EmbedAsync(string baseUrl, string model, string input, CancellationToken cancellationToken);
}

/// <summary>Meldet, dass der lokale Ollama-Dienst nicht erreichbar ist oder keine gültige Antwort geliefert hat.</summary>
public sealed class OllamaUnavailableException(string message) : Exception(message);

/// <summary>Ruft die HTTP-Schnittstelle von Ollama über Chat-, Embedding- und Modelllisten-Endpunkte auf.</summary>
public sealed class OllamaClient(IHttpClientFactory httpClientFactory) : IOllamaClient
{
    /// <summary>Prüft die Modellliste des Dienstes auf das gewünschte Chat- und Embedding-Modell.</summary>
    public async Task<bool> CheckModelsAsync(
        string baseUrl, string model, string embeddingModel, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await CreateClient().GetAsync($"{NormalizeBaseUrl(baseUrl)}/api/tags", cancellationToken);
            if (!response.IsSuccessStatusCode) return false;
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            if (!document.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
                return false;
            var names = models.EnumerateArray()
                .Select(item => item.TryGetProperty("name", out var name) ? name.GetString() : null)
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            return ContainsModel(names, model) && ContainsModel(names, embeddingModel);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or TaskCanceledException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Sendet einen nicht gestreamten Chat-Aufruf und liest die Antwortnachricht aus.</summary>
    public async Task<string> ChatAsync(
        string baseUrl, string model, IReadOnlyList<OllamaChatMessage> messages, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await CreateClient().PostAsJsonAsync(
                $"{NormalizeBaseUrl(baseUrl)}/api/chat",
                new
                {
                    model,
                    stream = false,
                    messages = messages.Select(message => new { role = message.Role, content = message.Content }),
                    options = new { temperature = 0.2 }
                },
                cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new OllamaUnavailableException("Der lokale Modelldienst hat die Anfrage abgelehnt.");
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var content = document.RootElement.TryGetProperty("message", out var message) &&
                          message.TryGetProperty("content", out var text)
                ? text.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(content))
                throw new OllamaUnavailableException("Der lokale Modelldienst hat keine Antwort geliefert.");
            return content.Trim();
        }
        catch (OllamaUnavailableException)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or InvalidOperationException)
        {
            throw new OllamaUnavailableException("Der lokale Modelldienst ist nicht erreichbar.");
        }
    }

    /// <summary>Erzeugt ein Embedding über den aktuellen Endpunkt und fällt auf den älteren Endpunkt zurück.</summary>
    public async Task<float[]> EmbedAsync(
        string baseUrl, string model, string input, CancellationToken cancellationToken)
    {
        var client = CreateClient();
        var endpoint = NormalizeBaseUrl(baseUrl);
        try
        {
            using var response = await client.PostAsJsonAsync(
                $"{endpoint}/api/embed", new { model, input }, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var values = await ReadEmbeddingsAsync(response, cancellationToken);
                if (values.Length > 0) return values;
            }
        }
        catch (HttpRequestException exception)
        {
            throw new OllamaUnavailableException(exception.Message);
        }
        catch (JsonException exception)
        {
            throw new OllamaUnavailableException(exception.Message);
        }

        try
        {
            using var fallback = await client.PostAsJsonAsync(
                $"{endpoint}/api/embeddings", new { model, prompt = input }, cancellationToken);
            if (!fallback.IsSuccessStatusCode)
                throw new OllamaUnavailableException("Das Embedding-Modell ist nicht erreichbar.");
            using var document = JsonDocument.Parse(await fallback.Content.ReadAsStringAsync(cancellationToken));
            if (!document.RootElement.TryGetProperty("embedding", out var embedding) ||
                embedding.ValueKind != JsonValueKind.Array)
                throw new OllamaUnavailableException("Das Embedding-Modell hat keine Vektoren geliefert.");
            return embedding.EnumerateArray().Select(value => value.GetSingle()).ToArray();
        }
        catch (OllamaUnavailableException)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or InvalidOperationException)
        {
            throw new OllamaUnavailableException("Das Embedding-Modell ist nicht erreichbar.");
        }
    }

    /// <summary>Liest den ersten Embedding-Vektor aus der Antwort des aktuellen Embedding-Endpunkts.</summary>
    private static async Task<float[]> ReadEmbeddingsAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (!document.RootElement.TryGetProperty("embeddings", out var embeddings) ||
            embeddings.ValueKind != JsonValueKind.Array || embeddings.GetArrayLength() == 0)
            return [];
        var first = embeddings[0];
        return first.ValueKind == JsonValueKind.Array
            ? first.EnumerateArray().Select(value => value.GetSingle()).ToArray()
            : [];
    }

    /// <summary>Prüft, ob ein Modellname in der Modellliste enthalten ist, auch mit implizitem latest-Tag.</summary>
    private static bool ContainsModel(HashSet<string> names, string model)
    {
        var normalized = model.Trim();
        if (normalized.Length == 0) return false;
        if (names.Contains(normalized)) return true;
        if (!normalized.Contains(':') && names.Contains($"{normalized}:latest")) return true;
        return false;
    }

    /// <summary>Entfernt abschließende Schrägstriche von der konfigurierten Basisadresse.</summary>
    private static string NormalizeBaseUrl(string baseUrl) => baseUrl.Trim().TrimEnd('/');

    /// <summary>Erstellt einen HttpClient für den lokalen Modelldienst.</summary>
    private HttpClient CreateClient() => httpClientFactory.CreateClient("Ollama");
}
