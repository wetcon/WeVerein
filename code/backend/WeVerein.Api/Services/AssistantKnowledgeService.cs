using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Beschreibt eine öffentlich abgerufene Webseite mit extrahiertem Text.</summary>
public sealed record CrawledPage(string Url, string Title, string Text);

/// <summary>Ruft öffentliche Webseiten einer freigegebenen Quelle ab und extrahiert lesbaren Text.</summary>
public interface IWebCrawler
{
    /// <summary>Durchsucht die Quelle ausgehend von der Startadresse bis zur Seitenbegrenzung.</summary>
    Task<IReadOnlyList<CrawledPage>> CrawlAsync(string startUrl, int maxPages, CancellationToken cancellationToken);
}

/// <summary>Sammelt Seiten derselben Domain per Breitensuche und beachtet robots.txt sowie HTML-Grundregeln.</summary>
public sealed partial class WebCrawler(IHttpClientFactory httpClientFactory) : IWebCrawler
{
    private const int MaxDepth = 2;

    /// <summary>Ruft die erlaubten Seiten ab, entfernt Skripte und Markup und sammelt weitere Links derselben Quelle.</summary>
    public async Task<IReadOnlyList<CrawledPage>> CrawlAsync(
        string startUrl, int maxPages, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(startUrl, UriKind.Absolute, out var startUri) ||
            (startUri.Scheme != Uri.UriSchemeHttp && startUri.Scheme != Uri.UriSchemeHttps))
            return [];
        var client = httpClientFactory.CreateClient("WebCrawler");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("WeVerein-Herbert/1.0");
        var robots = await LoadRobotsAsync(client, startUri, cancellationToken);
        var prefix = startUri.AbsolutePath is "/" or "" ? "" : startUri.AbsolutePath.TrimEnd('/');
        var queue = new Queue<(Uri Uri, int Depth)>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pages = new List<CrawledPage>();
        queue.Enqueue((NormalizeUri(startUri), 0));
        visited.Add(NormalizeKey(startUri));
        while (queue.Count > 0 && pages.Count < maxPages)
        {
            var (uri, depth) = queue.Dequeue();
            if (IsDisallowed(robots, uri.AbsolutePath)) continue;
            try
            {
                using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (!response.IsSuccessStatusCode) continue;
                var mediaType = response.Content.Headers.ContentType?.MediaType ?? "";
                if (!mediaType.Contains("html", StringComparison.OrdinalIgnoreCase)) continue;
                var html = await response.Content.ReadAsStringAsync(cancellationToken);
                var title = ExtractTitle(html) ?? uri.AbsoluteUri;
                var text = ExtractText(html);
                if (text.Length >= 40) pages.Add(new CrawledPage(uri.AbsoluteUri, title, text));
                if (depth >= MaxDepth) continue;
                foreach (var link in ExtractLinks(html, uri))
                {
                    if (!visited.Add(NormalizeKey(link))) continue;
                    if (!string.Equals(link.Host, startUri.Host, StringComparison.OrdinalIgnoreCase)) continue;
                    if (prefix.Length > 0 && !link.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (ShouldSkipPath(link.AbsolutePath)) continue;
                    queue.Enqueue((NormalizeUri(link), depth + 1));
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException)
            {
                if (cancellationToken.IsCancellationRequested) throw;
            }
        }
        return pages;
    }

    /// <summary>Lädt die robots.txt der Domain und liest Disallow-Einträge für alle Benutzer.</summary>
    private static async Task<IReadOnlyList<string>> LoadRobotsAsync(
        HttpClient client, Uri startUri, CancellationToken cancellationToken)
    {
        try
        {
            var robotsUri = new Uri($"{startUri.Scheme}://{startUri.Authority}/robots.txt");
            var content = await client.GetStringAsync(robotsUri, cancellationToken);
            var disallows = new List<string>();
            var applies = false;
            foreach (var rawLine in content.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("User-agent:", StringComparison.OrdinalIgnoreCase))
                {
                    applies = line["User-agent:".Length..].Trim() is "*" or "WeVerein-Herbert";
                    continue;
                }
                if (!applies || !line.StartsWith("Disallow:", StringComparison.OrdinalIgnoreCase)) continue;
                var path = line["Disallow:".Length..].Trim();
                if (path.Length > 0) disallows.Add(path);
            }
            return disallows;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return [];
        }
    }

    /// <summary>Prüft einen Pfad gegen die gesammelten Disallow-Regeln.</summary>
    private static bool IsDisallowed(IReadOnlyList<string> disallows, string path) =>
        disallows.Any(rule => path.StartsWith(rule, StringComparison.OrdinalIgnoreCase));

    /// <summary>Filtert typische nicht indexierbare Pfade wie Login, Suche oder Verwaltung aus.</summary>
    private static bool ShouldSkipPath(string path) =>
        path.Contains("login", StringComparison.OrdinalIgnoreCase) ||
        path.Contains("logout", StringComparison.OrdinalIgnoreCase) ||
        path.Contains("/search", StringComparison.OrdinalIgnoreCase) ||
        path.Contains("/admin", StringComparison.OrdinalIgnoreCase);

    /// <summary>Entfernt Fragmente und vereinheitlicht die Schreibweise einer absoluten Adresse.</summary>
    private static Uri NormalizeUri(Uri uri) => new(uri.GetLeftPart(UriPartial.Query).TrimEnd('/'));

    /// <summary>Liefert einen Vergleichsschlüssel ohne Fragment für die Besuchsliste.</summary>
    private static string NormalizeKey(Uri uri) => NormalizeUri(uri).AbsoluteUri.TrimEnd('/');

    /// <summary>Liest den Titel einer HTML-Seite.</summary>
    private static string? ExtractTitle(string html)
    {
        var match = TitleRegex().Match(html);
        if (!match.Success) return null;
        var text = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
        return text.Length == 0 ? null : text.Length > 300 ? text[..300] : text;
    }

    /// <summary>Extrahiert lesbaren Text aus HTML unter Entfernung von Skript-, Stil- und Navigationsmarkup.</summary>
    private static string ExtractText(string html)
    {
        var cleaned = ScriptStyleRegex().Replace(html, " ");
        cleaned = TagRegex().Replace(cleaned, " ");
        cleaned = WebUtility.HtmlDecode(cleaned);
        return WhitespaceRegex().Replace(cleaned, " ").Trim();
    }

    /// <summary>Liest absolute und relative Links aus Ankerelementen einer Seite.</summary>
    private static IEnumerable<Uri> ExtractLinks(string html, Uri baseUri)
    {
        foreach (Match match in HrefRegex().Matches(html))
        {
            var value = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
            if (value.Length == 0 || value.StartsWith('#') || value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
                value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!Uri.TryCreate(baseUri, value, out var resolved)) continue;
            if (resolved.Scheme != Uri.UriSchemeHttp && resolved.Scheme != Uri.UriSchemeHttps) continue;
            yield return resolved;
        }
    }

    [GeneratedRegex(@"<\s*title[^>]*>(.*?)<\s*/\s*title\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TitleRegex();

    [GeneratedRegex(@"<\s*(script|style|noscript|svg|nav|header|footer)[^>]*>.*?<\s*/\s*\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptStyleRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex HrefRegex();
}

/// <summary>Beschreibt einen gefundenen Wissensausschnitt samt Quelle und Bewertung.</summary>
public sealed record AssistantSearchResult(
    string SourceName,
    string Title,
    string Url,
    string Snippet,
    double Score);

/// <summary>Indiziert freigegebene Webquellen lokal und durchsucht sie semantisch beziehungsweise lexikalisch.</summary>
public interface IAssistantKnowledgeService
{
    /// <summary>Ruft freigegebene Quellen ab, erzeugt Embeddings und ersetzt deren lokalen Suchindex.</summary>
    Task<OllamaIndexRefreshResponse> RefreshAsync(Guid organizationId, Guid? sourceId, CancellationToken cancellationToken);

    /// <summary>Liefert die passendsten Ausschnitte der freigegebenen Quellen für eine Frage.</summary>
    Task<IReadOnlyList<AssistantSearchResult>> SearchAsync(
        Guid organizationId, string query, CancellationToken cancellationToken);
}

/// <summary>Implementiert Indexierung und Suche über die lokal gespeicherten Wissensausschnitte.</summary>
public sealed class AssistantKnowledgeService(
    WeVereinDbContext db,
    IOllamaSettingsService settingsService,
    IOllamaClient ollama,
    IWebCrawler crawler) : IAssistantKnowledgeService
{
    private const int MaxPagesPerSource = 30;
    private const int MaxChunkLength = 900;

    /// <summary>Durchsucht die aktiven Quellen, erzeugt Embeddings und ersetzt den Index je Quelle nur bei Erfolg.</summary>
    public async Task<OllamaIndexRefreshResponse> RefreshAsync(
        Guid organizationId, Guid? sourceId, CancellationToken cancellationToken)
    {
        var settings = await settingsService.GetEffectiveAsync(organizationId, cancellationToken);
        if (settings is null || !settings.IsEnabled)
            throw new InvalidOperationException("Herbert muss dafür in den Vereinsdaten aktiviert sein.");
        var sourceQuery = db.AssistantWebSources.Where(item => item.OrganizationId == organizationId &&
            (sourceId == null || item.AssistantWebSourceId == sourceId));
        var sources = await sourceQuery.OrderBy(item => item.SortOrder).ToListAsync(cancellationToken);
        if (sources.Count == 0)
            return new OllamaIndexRefreshResponse(0, 0, 0, ["Es sind keine Wissensquellen freigegeben."]);

        var errors = new List<string>();
        var updatedSources = 0;
        var pageCount = 0;
        var chunkCount = 0;
        foreach (var source in sources)
        {
            if (!source.IsEnabled) continue;
            try
            {
                var pages = await crawler.CrawlAsync(source.Url, MaxPagesPerSource, cancellationToken);
                if (pages.Count == 0)
                {
                    source.LastIndexError = "Es wurden keine öffentlichen Seiten gefunden.";
                    errors.Add($"{source.Name}: Es wurden keine öffentlichen Seiten gefunden.");
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }
                var chunks = new List<AssistantKnowledgeChunk>();
                foreach (var page in pages)
                {
                    foreach (var text in SplitIntoChunks(page.Text))
                    {
                        var embedding = await ollama.EmbedAsync(settings.BaseUrl, settings.EmbeddingModel, $"{page.Title}\n{text}", cancellationToken);
                        chunks.Add(new AssistantKnowledgeChunk
                        {
                            AssistantKnowledgeChunkId = Guid.NewGuid(),
                            OrganizationId = organizationId,
                            SourceId = source.AssistantWebSourceId,
                            Url = page.Url.Length > 500 ? page.Url[..500] : page.Url,
                            Title = page.Title.Length > 300 ? page.Title[..300] : page.Title,
                            Content = text,
                            Embedding = JsonSerializer.Serialize(embedding),
                            IndexedAt = DateTimeOffset.UtcNow
                        });
                    }
                }
                if (chunks.Count == 0)
                {
                    source.LastIndexError = "Es konnten keine Textabschnitte indexiert werden.";
                    errors.Add($"{source.Name}: Es konnten keine Textabschnitte indexiert werden.");
                    await db.SaveChangesAsync(cancellationToken);
                    continue;
                }
                var oldChunks = await db.AssistantKnowledgeChunks.Where(item => item.SourceId == source.AssistantWebSourceId)
                    .ToListAsync(cancellationToken);
                db.AssistantKnowledgeChunks.RemoveRange(oldChunks);
                db.AssistantKnowledgeChunks.AddRange(chunks);
                source.LastIndexedAt = DateTimeOffset.UtcNow;
                source.LastIndexError = null;
                updatedSources++;
                pageCount += pages.Count;
                chunkCount += chunks.Count;
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (exception is OllamaUnavailableException or HttpRequestException or InvalidOperationException)
            {
                source.LastIndexError = exception is OllamaUnavailableException
                    ? "Der lokale Modelldienst war während der Indexierung nicht erreichbar."
                    : "Die Wissensquelle konnte nicht indexiert werden.";
                errors.Add($"{source.Name}: {source.LastIndexError}");
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        return new OllamaIndexRefreshResponse(updatedSources, pageCount, chunkCount, errors);
    }

    /// <summary>Vergleicht die Frage mit indizierten Abschnitten per Embedding oder Stichwortüberschneidung und liefert die besten Treffer.</summary>
    public async Task<IReadOnlyList<AssistantSearchResult>> SearchAsync(
        Guid organizationId, string query, CancellationToken cancellationToken)
    {
        var trimmed = query.Trim();
        if (trimmed.Length == 0) return [];
        var settings = await settingsService.GetEffectiveAsync(organizationId, cancellationToken);
        if (settings is null || !settings.IsEnabled) return [];
        var enabledSourceIds = await db.AssistantWebSources.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.IsEnabled)
            .Select(item => item.AssistantWebSourceId).ToListAsync(cancellationToken);
        if (enabledSourceIds.Count == 0) return [];
        var sources = await db.AssistantWebSources.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && enabledSourceIds.Contains(item.AssistantWebSourceId))
            .ToDictionaryAsync(item => item.AssistantWebSourceId, cancellationToken);
        var chunks = await db.AssistantKnowledgeChunks.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && enabledSourceIds.Contains(item.SourceId))
            .ToListAsync(cancellationToken);
        if (chunks.Count == 0) return [];

        float[]? queryEmbedding = null;
        try
        {
            queryEmbedding = await ollama.EmbedAsync(settings.BaseUrl, settings.EmbeddingModel, trimmed, cancellationToken);
        }
        catch (Exception exception) when (exception is OllamaUnavailableException or HttpRequestException)
        {
            queryEmbedding = null;
        }
        var queryTerms = Tokenize(trimmed);
        var scored = new List<AssistantSearchResult>();
        foreach (var chunk in chunks)
        {
            var score = 0.0;
            var embedding = ParseEmbedding(chunk.Embedding);
            if (queryEmbedding is { Length: > 0 } && embedding.Length == queryEmbedding.Length)
                score = CosineSimilarity(queryEmbedding, embedding);
            if (queryTerms.Count > 0)
            {
                var contentTerms = Tokenize($"{chunk.Title} {chunk.Content}");
                var overlap = queryTerms.Count(term => contentTerms.Contains(term));
                var lexical = overlap / (double)queryTerms.Count;
                score = queryEmbedding is { Length: > 0 } ? score + lexical * 0.25 : lexical;
            }
            if (score <= 0) continue;
            var source = sources.GetValueOrDefault(chunk.SourceId);
            var sourceName = source?.Name ?? "Quelle";
            var title = chunk.Title.StartsWith(sourceName, StringComparison.OrdinalIgnoreCase)
                ? chunk.Title
                : $"{sourceName}: {chunk.Title}";
            var snippet = chunk.Content.Length > 320 ? $"{chunk.Content[..320]}…" : chunk.Content;
            scored.Add(new AssistantSearchResult(sourceName, title, chunk.Url, snippet, score));
        }
        return scored.OrderByDescending(item => item.Score)
            .ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase)
            .GroupBy(item => item.Url, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Take(4)
            .ToArray();
    }

    /// <summary>Zerlegt einen Seitentext in überlappende Abschnitte von höchstens 900 Zeichen.</summary>
    private static IEnumerable<string> SplitIntoChunks(string text)
    {
        var normalized = text.Trim();
        if (normalized.Length == 0) yield break;
        if (normalized.Length <= MaxChunkLength)
        {
            yield return normalized;
            yield break;
        }
        var sentences = Regex.Split(normalized, @"(?<=[.!?])\s+");
        var current = new StringBuilder();
        foreach (var sentence in sentences)
        {
            if (current.Length > 0 && current.Length + sentence.Length + 1 > MaxChunkLength)
            {
                yield return current.ToString().Trim();
                current.Clear();
            }
            if (sentence.Length > MaxChunkLength)
            {
                for (var offset = 0; offset < sentence.Length; offset += MaxChunkLength - 100)
                {
                    var length = Math.Min(MaxChunkLength, sentence.Length - offset);
                    yield return sentence.Substring(offset, length).Trim();
                    if (offset + length >= sentence.Length) break;
                    offset -= 100;
                }
                continue;
            }
            if (current.Length > 0) current.Append(' ');
            current.Append(sentence);
        }
        if (current.Length > 0) yield return current.ToString().Trim();
    }

    /// <summary>Liest ein gespeichertes Embedding defensiv aus JSON.</summary>
    private static float[] ParseEmbedding(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return [];
        try
        {
            return JsonSerializer.Deserialize<float[]>(value) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Berechnet die Kosinus-Ähnlichkeit zweier gleich langer Vektoren.</summary>
    private static double CosineSimilarity(float[] left, float[] right)
    {
        double dot = 0, leftNorm = 0, rightNorm = 0;
        for (var index = 0; index < left.Length; index++)
        {
            dot += left[index] * right[index];
            leftNorm += left[index] * left[index];
            rightNorm += right[index] * right[index];
        }
        return leftNorm == 0 || rightNorm == 0 ? 0 : dot / (Math.Sqrt(leftNorm) * Math.Sqrt(rightNorm));
    }

    /// <summary>Zerlegt einen Suchtext in kleingeschriebene Wörter ab drei Zeichen.</summary>
    private static HashSet<string> Tokenize(string value) =>
        Regex.Matches(value.ToLowerInvariant(), @"[\p{L}\p{N}]{3,}")
            .Select(match => match.Value)
            .ToHashSet(StringComparer.Ordinal);
}
