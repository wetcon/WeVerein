namespace WeVerein.Api.Domain;

/// <summary>Speichert die organisationsgebundene Anbindung an ein lokales Ollama-Modell.</summary>
public sealed class OrganizationOllamaSettings
{
    public Guid OrganizationId { get; set; }
    public bool IsEnabled { get; set; }
    public required string BaseUrl { get; set; }
    public required string Model { get; set; }
    public required string EmbeddingModel { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
}

/// <summary>Beschreibt eine öffentliche Webseite, die Herbert durchsuchen darf.</summary>
public sealed class AssistantWebSource
{
    public Guid AssistantWebSourceId { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string Url { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTimeOffset? LastIndexedAt { get; set; }
    public string? LastIndexError { get; set; }
}

/// <summary>Enthält einen indizierten Textabschnitt einer Wissensquelle samt optionalem Embedding.</summary>
public sealed class AssistantKnowledgeChunk
{
    public Guid AssistantKnowledgeChunkId { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid SourceId { get; set; }
    public required string Url { get; set; }
    public required string Title { get; set; }
    public required string Content { get; set; }
    public string? Embedding { get; set; }
    public DateTimeOffset IndexedAt { get; set; }
}
