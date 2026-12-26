namespace WeVerein.Api.Contracts;

/// <summary>Beschreibt eine freigegebene öffentliche Webseite samt Indexierungsstatus.</summary>
public sealed record AssistantWebSourceResponse(
    Guid SourceId,
    string Name,
    string Url,
    bool IsEnabled,
    DateTimeOffset? LastIndexedAt,
    string? LastIndexError);

/// <summary>Enthält die Herbert-Konfiguration einer Organisation und ihre Wissensquellen.</summary>
public sealed record OllamaSettingsResponse(
    bool IsEnabled,
    string BaseUrl,
    string Model,
    string EmbeddingModel,
    IReadOnlyList<AssistantWebSourceResponse> Sources);

/// <summary>Beschreibt eine zu speichernde oder neu anzulegende öffentliche Wissensquelle.</summary>
public sealed class AssistantWebSourceRequest
{
    public Guid? SourceId { get; init; }
    public string? Name { get; init; }
    public string? Url { get; init; }
    public bool IsEnabled { get; init; } = true;
}

/// <summary>Enthält die zu speichernde Herbert-Konfiguration samt Wissensquellen.</summary>
public sealed class OllamaSettingsUpdateRequest
{
    public bool IsEnabled { get; init; }
    public string? BaseUrl { get; init; }
    public string? Model { get; init; }
    public string? EmbeddingModel { get; init; }
    public IReadOnlyList<AssistantWebSourceRequest>? Sources { get; init; }
}

/// <summary>Enthält die Verbindungsdaten für einen Test der lokalen Modellanbindung.</summary>
public sealed class OllamaConnectionTestRequest
{
    public string? BaseUrl { get; init; }
    public string? Model { get; init; }
    public string? EmbeddingModel { get; init; }
}

/// <summary>Beschreibt das Ergebnis einer Verbindungsprüfung zu Ollama.</summary>
public sealed record OllamaConnectionTestResponse(bool Connected, string Message);

/// <summary>Fasst das Ergebnis einer Indexierungsrunde für öffentliche Webseiten zusammen.</summary>
public sealed record OllamaIndexRefreshResponse(
    int SourcesUpdated,
    int PagesIndexed,
    int ChunksIndexed,
    IReadOnlyList<string> Errors);

/// <summary>Meldet, ob Herbert für die aktuelle Mitgliedersitzung verfügbar ist.</summary>
public sealed record AssistantStatusResponse(bool Available);

/// <summary>Beschreibt eine vorherige Chatnachricht, die ohne Speicherung an das Modell übergeben wird.</summary>
public sealed record AssistantChatMessage(string Role, string Content);

/// <summary>Enthält eine Frage an Herbert sowie optional den bisherigen Gesprächsverlauf.</summary>
public sealed class AssistantChatRequest
{
    public string? Question { get; init; }
    public IReadOnlyList<AssistantChatMessage>? History { get; init; }
}

/// <summary>Beschreibt eine Quelle einer Herbert-Antwort mit direktem Link.</summary>
public sealed record AssistantSourceResponse(string Title, string Url, bool External, string? Snippet = null);

/// <summary>Enthält die Antwort von Herbert und die verwendeten Quellen.</summary>
public sealed record AssistantChatResponse(string Answer, IReadOnlyList<AssistantSourceResponse> Sources);

/// <summary>Enthält eine natürlichsprachige Frage für die Mitgliederfilterung.</summary>
public sealed class MemberFilterSuggestionRequest
{
    public string? Question { get; init; }
}

/// <summary>Enthält die aus einer Frage erkannten Filterwerte und eine lesbare Zusammenfassung.</summary>
public sealed record MemberFilterSuggestionResponse(
    string? Search,
    string[]? Status,
    string[]? MemberType,
    string? AccessStatus,
    bool? HasNoBankAccount,
    DateOnly? EntryDateFrom,
    DateOnly? EntryDateTo,
    string Summary);
