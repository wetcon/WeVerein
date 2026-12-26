using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Enthält die effektive, organisationsgebundene Konfiguration der lokalen Modellanbindung.</summary>
public sealed record EffectiveOllamaSettings(
    bool IsEnabled,
    string BaseUrl,
    string Model,
    string EmbeddingModel);

/// <summary>Verwaltet Herbert-Einstellungen, freigegebene Webquellen und Verbindungstests je Organisation.</summary>
public interface IOllamaSettingsService
{
    /// <summary>Liefert die gespeicherten Einstellungen oder die deaktivierten Vorgabewerte samt Standardquellen.</summary>
    Task<OllamaSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Prüft und speichert die Einstellungen samt Webquellen und protokolliert nur Feldnamen.</summary>
    Task<OllamaSettingsResponse> UpdateAsync(
        Guid organizationId, Guid actorId, OllamaSettingsUpdateRequest request, CancellationToken cancellationToken);

    /// <summary>Prüft mit den übergebenen Werten, ob Ollama und beide Modelle erreichbar sind.</summary>
    Task<OllamaConnectionTestResponse> TestAsync(OllamaConnectionTestRequest request, CancellationToken cancellationToken);

    /// <summary>Meldet, ob Herbert für die Organisation aktiviert und damit grundsätzlich verfügbar ist.</summary>
    Task<bool> IsEnabledAsync(Guid organizationId, CancellationToken cancellationToken);

    /// <summary>Liefert die effektive Konfiguration für Assistent und Mitgliederfilter.</summary>
    Task<EffectiveOllamaSettings?> GetEffectiveAsync(Guid organizationId, CancellationToken cancellationToken);
}

/// <summary>Speichert Herbert-Einstellungen und Webquellen organisationsgebunden in SQLite.</summary>
public sealed class OllamaSettingsService(
    WeVereinDbContext db,
    IOllamaClient ollama) : IOllamaSettingsService
{
    private const string DefaultBaseUrl = "http://localhost:11434";
    private const string DefaultModel = "qwen2.5:7b";
    private const string DefaultEmbeddingModel = "nomic-embed-text";

    private static readonly (string Name, string Url)[] DefaultSources =
    [
        ("WeVerein-Hilfe", "https://weverein.de/help"),
        ("Holzschwanger SV", "https://www.holzschwanger-sv.de"),
        ("FuPa", "https://www.fupa.de")
    ];

    /// <summary>Lädt die Einstellungen einer Organisation und legt bei fehlenden Quellen die Standardquellen an.</summary>
    public async Task<OllamaSettingsResponse> GetAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var sources = await EnsureSourcesAsync(organizationId, cancellationToken);
        var stored = await db.OrganizationOllamaSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        return new OllamaSettingsResponse(
            stored?.IsEnabled ?? false,
            stored?.BaseUrl ?? DefaultBaseUrl,
            stored?.Model ?? DefaultModel,
            stored?.EmbeddingModel ?? DefaultEmbeddingModel,
            sources.Select(ToResponse).ToArray());
    }

    /// <summary>Validiert die Eingaben, aktualisiert Einstellungen und synchronisiert die Quellenliste.</summary>
    public async Task<OllamaSettingsResponse> UpdateAsync(
        Guid organizationId, Guid actorId, OllamaSettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        var baseUrl = NormalizeConnectionValue(request.BaseUrl, DefaultBaseUrl, "BaseUrl");
        var model = NormalizeConnectionValue(request.Model, DefaultModel, "Model");
        var embeddingModel = NormalizeConnectionValue(request.EmbeddingModel, DefaultEmbeddingModel, "EmbeddingModel");
        if (request.IsEnabled)
        {
            if (string.IsNullOrWhiteSpace(request.BaseUrl))
                throw new ArgumentException("Bei aktivierter Anbindung ist die Ollama-Basis-URL erforderlich.", nameof(request.BaseUrl));
            if (string.IsNullOrWhiteSpace(request.Model))
                throw new ArgumentException("Bei aktivierter Anbindung ist ein Modell erforderlich.", nameof(request.Model));
            if (string.IsNullOrWhiteSpace(request.EmbeddingModel))
                throw new ArgumentException("Bei aktivierter Anbindung ist ein Embedding-Modell erforderlich.", nameof(request.EmbeddingModel));
        }

        ValidateBaseUrl(baseUrl, "BaseUrl");
        ValidateModelName(model, "Model");
        ValidateModelName(embeddingModel, "EmbeddingModel");

        var incomingSources = request.Sources is null ? null : ValidateSources(request.Sources);
        await EnsureSourcesAsync(organizationId, cancellationToken);
        var existing = await db.OrganizationOllamaSettings.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId, cancellationToken);
        var changedFields = new List<string>();
        if (existing is null)
        {
            existing = new OrganizationOllamaSettings
            {
                OrganizationId = organizationId, IsEnabled = request.IsEnabled, BaseUrl = baseUrl,
                Model = model, EmbeddingModel = embeddingModel, UpdatedAt = DateTimeOffset.UtcNow, UpdatedBy = actorId
            };
            db.OrganizationOllamaSettings.Add(existing);
            changedFields.Add("IsEnabled");
            changedFields.Add("BaseUrl");
            changedFields.Add("Model");
            changedFields.Add("EmbeddingModel");
        }
        else
        {
            if (existing.IsEnabled != request.IsEnabled) changedFields.Add("IsEnabled");
            if (existing.BaseUrl != baseUrl) changedFields.Add("BaseUrl");
            if (existing.Model != model) changedFields.Add("Model");
            if (existing.EmbeddingModel != embeddingModel) changedFields.Add("EmbeddingModel");
            existing.IsEnabled = request.IsEnabled;
            existing.BaseUrl = baseUrl;
            existing.Model = model;
            existing.EmbeddingModel = embeddingModel;
            existing.UpdatedAt = DateTimeOffset.UtcNow;
            existing.UpdatedBy = actorId;
        }

        if (incomingSources is not null)
        {
            var sources = await db.AssistantWebSources.Where(item => item.OrganizationId == organizationId)
                .ToListAsync(cancellationToken);
            var existingById = sources.ToDictionary(item => item.AssistantWebSourceId);
            var keepIds = new HashSet<Guid>();
            for (var index = 0; index < incomingSources.Count; index++)
            {
                var incoming = incomingSources[index];
                if (incoming.SourceId is { } sourceId && existingById.TryGetValue(sourceId, out var source))
                {
                    if (source.Url != incoming.Url || source.Name != incoming.Name || source.IsEnabled != incoming.IsEnabled || source.SortOrder != index)
                        changedFields.Add("Sources");
                    if (source.Url != incoming.Url)
                    {
                        var obsoleteChunks = await db.AssistantKnowledgeChunks.Where(chunk => chunk.SourceId == sourceId)
                            .ToListAsync(cancellationToken);
                        db.AssistantKnowledgeChunks.RemoveRange(obsoleteChunks);
                    }
                    source.Name = incoming.Name;
                    source.Url = incoming.Url;
                    source.IsEnabled = incoming.IsEnabled;
                    source.SortOrder = index;
                    keepIds.Add(sourceId);
                }
                else
                {
                    var created = new AssistantWebSource
                    {
                        AssistantWebSourceId = Guid.NewGuid(),
                        OrganizationId = organizationId,
                        Name = incoming.Name,
                        Url = incoming.Url,
                        IsEnabled = incoming.IsEnabled,
                        SortOrder = index
                    };
                    db.AssistantWebSources.Add(created);
                    keepIds.Add(created.AssistantWebSourceId);
                    changedFields.Add("Sources");
                }
            }
            var removed = sources.Where(item => !keepIds.Contains(item.AssistantWebSourceId)).ToArray();
            if (removed.Length > 0)
            {
                db.AssistantWebSources.RemoveRange(removed);
                changedFields.Add("Sources");
            }
        }

        if (changedFields.Count > 0)
        {
            db.AuditEntries.Add(new AuditEntry
            {
                AuditEntryId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AdministratorId = actorId,
                Action = "OllamaSettingsUpdated",
                EntityType = "OrganizationOllamaSettings",
                EntityId = organizationId,
                OccurredAt = DateTimeOffset.UtcNow,
                ChangeSummary = $"Herbert-Einstellungen geändert: {string.Join(", ", changedFields.Distinct())}."
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(organizationId, cancellationToken);
    }

    /// <summary>Prüft die übergebene Verbindung gegen Ollama und meldet das Ergebnis verständlich zurück.</summary>
    public async Task<OllamaConnectionTestResponse> TestAsync(
        OllamaConnectionTestRequest request, CancellationToken cancellationToken)
    {
        var baseUrl = request.BaseUrl?.Trim() ?? "";
        var model = request.Model?.Trim() ?? "";
        var embeddingModel = request.EmbeddingModel?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(model) ||
            string.IsNullOrWhiteSpace(embeddingModel))
            return new OllamaConnectionTestResponse(false, "Bitte Basis-URL, Modell und Embedding-Modell angeben.");
        try
        {
            ValidateBaseUrl(baseUrl, nameof(request.BaseUrl));
            ValidateModelName(model, nameof(request.Model));
            ValidateModelName(embeddingModel, nameof(request.EmbeddingModel));
        }
        catch (ArgumentException exception)
        {
            return new OllamaConnectionTestResponse(false, exception.Message);
        }
        var connected = await ollama.CheckModelsAsync(baseUrl, model, embeddingModel, cancellationToken);
        return connected
            ? new OllamaConnectionTestResponse(true, "Modell und Embedding-Modell sind erreichbar.")
            : new OllamaConnectionTestResponse(false, "Der lokale Modelldienst ist nicht erreichbar oder ein Modell fehlt.");
    }

    /// <summary>Prüft ohne Netzwerkaufruf, ob die Anbindung für die Organisation aktiviert ist.</summary>
    public Task<bool> IsEnabledAsync(Guid organizationId, CancellationToken cancellationToken) =>
        db.OrganizationOllamaSettings.AsNoTracking()
            .AnyAsync(item => item.OrganizationId == organizationId && item.IsEnabled, cancellationToken);

    /// <summary>Liefert die gespeicherten Wirteinstellungen oder null, wenn keine Konfiguration existiert.</summary>
    public async Task<EffectiveOllamaSettings?> GetEffectiveAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var stored = await db.OrganizationOllamaSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        return stored is null
            ? null
            : new EffectiveOllamaSettings(stored.IsEnabled, stored.BaseUrl, stored.Model, stored.EmbeddingModel);
    }

    /// <summary>Legt die drei Standard-Wissensquellen an, sofern für die Organisation noch keine existieren.</summary>
    private async Task<List<AssistantWebSource>> EnsureSourcesAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        var sources = await db.AssistantWebSources.Where(item => item.OrganizationId == organizationId)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Name).ToListAsync(cancellationToken);
        if (sources.Count > 0) return sources;
        for (var index = 0; index < DefaultSources.Length; index++)
        {
            sources.Add(new AssistantWebSource
            {
                AssistantWebSourceId = Guid.NewGuid(),
                OrganizationId = organizationId,
                Name = DefaultSources[index].Name,
                Url = DefaultSources[index].Url,
                IsEnabled = true,
                SortOrder = index
            });
        }
        db.AssistantWebSources.AddRange(sources);
        await db.SaveChangesAsync(cancellationToken);
        return sources;
    }

    /// <summary>Prüft und normalisiert die eingegebenen Webquellen und lehnt doppelte Adressen ab.</summary>
    private static List<ValidatedSource> ValidateSources(IReadOnlyList<AssistantWebSourceRequest> requests)
    {
        if (requests.Count > 20) throw new ArgumentException("Es können höchstens 20 Wissensquellen freigegeben werden.");
        var result = new List<ValidatedSource>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var request in requests)
        {
            var name = request.Name?.Trim() ?? "";
            var url = request.Url?.Trim() ?? "";
            if (name.Length == 0 || name.Length > 200)
                throw new ArgumentException("Jede Wissensquelle benötigt einen Namen mit höchstens 200 Zeichen.");
            ValidateSourceUrl(url);
            if (!seenUrls.Add(url))
                throw new ArgumentException("Jede Wissensquelle darf nur einmal vorkommen.");
            result.Add(new ValidatedSource(request.SourceId, name, url, request.IsEnabled));
        }
        return result;
    }

    /// <summary>Prüft eine öffentliche Quelladresse auf absolute HTTP(S)-Form ohne Zugangsdaten.</summary>
    private static void ValidateSourceUrl(string value)
    {
        if (value.Length is 0 or > 500 ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException("Jede Wissensquelle muss eine absolute HTTP- oder HTTPS-Adresse ohne Zugangsdaten und Fragment sein.");
    }

    /// <summary>Prüft die Basis-URL der Ollama-Anbindung auf eine zulässige absolute Adresse.</summary>
    private static void ValidateBaseUrl(string value, string parameterName)
    {
        if (value.Length is 0 or > 500 ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new ArgumentException("Die Ollama-Basis-URL muss eine absolute HTTP- oder HTTPS-Adresse ohne Zugangsdaten, Query oder Fragment sein.", parameterName);
    }

    /// <summary>Prüft einen Modellnamen auf Länge und fehlende Leerzeichen am Rand.</summary>
    private static void ValidateModelName(string value, string parameterName)
    {
        if (value.Length is 0 or > 200)
            throw new ArgumentException("Der Modellname darf höchstens 200 Zeichen enthalten.", parameterName);
    }

    /// <summary>Normalisiert einen Verbindungswert und verwendet bei leerer Eingabe den Vorgabewert.</summary>
    private static string NormalizeConnectionValue(string? value, string fallback, string parameterName)
    {
        var normalized = value?.Trim() ?? "";
        if (normalized.Length > 500)
            throw new ArgumentException("Der Wert ist zu lang.", parameterName);
        return normalized.Length == 0 ? fallback : normalized;
    }

    /// <summary>Projiziert eine gespeicherte Wissensquelle in die API-Antwort.</summary>
    private static AssistantWebSourceResponse ToResponse(AssistantWebSource source) =>
        new(source.AssistantWebSourceId, source.Name, source.Url, source.IsEnabled, source.LastIndexedAt, source.LastIndexError);

    /// <summary>Enthält eine validierte, noch nicht gespeicherte Wissensquelle.</summary>
    private sealed record ValidatedSource(Guid? SourceId, string Name, string Url, bool IsEnabled);
}
