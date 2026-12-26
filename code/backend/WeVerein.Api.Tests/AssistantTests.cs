using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Services;

namespace WeVerein.Api.Tests;

/// <summary>Prüft Herbert-Einstellungen, Wissensindex, Assistenten-Chat und Mitgliederfilter per Frage mit austauschbaren Diensten.</summary>
public sealed class AssistantTests
{
    /// <summary>Liefert Vorgabewerte, legt Standardquellen an und speichert nur gültige Einstellungen mit Protokollierung.</summary>
    [Fact]
    public async Task OllamaSettingsDefaultsValidateAndAuditChanges()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        SeedAdministrator(db, organizationId, actorId);
        await db.SaveChangesAsync();
        var ollama = new FakeOllamaClient();
        var settings = new OllamaSettingsService(db, ollama);

        var initial = await settings.GetAsync(organizationId, CancellationToken.None);
        Assert.False(initial.IsEnabled);
        Assert.Equal("http://localhost:11434", initial.BaseUrl);
        Assert.Equal("qwen2.5:7b", initial.Model);
        Assert.Equal("nomic-embed-text", initial.EmbeddingModel);
        Assert.Equal(["WeVerein-Hilfe", "Holzschwanger SV", "FuPa"], initial.Sources.Select(item => item.Name));
        Assert.Contains(initial.Sources, item => item.Url == "https://www.holzschwanger-sv.de");
        Assert.Contains(initial.Sources, item => item.Url == "https://www.fupa.de");
        Assert.False(await settings.IsEnabledAsync(organizationId, CancellationToken.None));

        await Assert.ThrowsAsync<ArgumentException>(() => settings.UpdateAsync(organizationId, actorId,
            new OllamaSettingsUpdateRequest { IsEnabled = true, BaseUrl = "", Model = "m", EmbeddingModel = "e" },
            CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => settings.UpdateAsync(organizationId, actorId,
            new OllamaSettingsUpdateRequest { IsEnabled = true, BaseUrl = "ftp://localhost", Model = "m", EmbeddingModel = "e" },
            CancellationToken.None));

        var saved = await settings.UpdateAsync(organizationId, actorId, new OllamaSettingsUpdateRequest
        {
            IsEnabled = true,
            BaseUrl = "http://localhost:11434",
            Model = "qwen2.5:7b",
            EmbeddingModel = "nomic-embed-text",
            Sources =
            [
                new AssistantWebSourceRequest { Name = "HSV-Website", Url = "https://www.holzschwanger-sv.de", IsEnabled = true },
                new AssistantWebSourceRequest { Name = "FuPa", Url = "https://www.fupa.de", IsEnabled = false }
            ]
        }, CancellationToken.None);
        Assert.True(saved.IsEnabled);
        Assert.Equal(2, saved.Sources.Count);
        Assert.False(saved.Sources.Single(item => item.Name == "FuPa").IsEnabled);
        Assert.True(await settings.IsEnabledAsync(organizationId, CancellationToken.None));
        var audit = await db.AuditEntries.SingleAsync(item => item.Action == "OllamaSettingsUpdated");
        Assert.Contains("IsEnabled", audit.ChangeSummary);
        Assert.Contains("Sources", audit.ChangeSummary);
        Assert.DoesNotContain("http://localhost:11434", audit.ChangeSummary);

        var connected = await settings.TestAsync(new OllamaConnectionTestRequest
        {
            BaseUrl = "http://localhost:11434", Model = "qwen2.5:7b", EmbeddingModel = "nomic-embed-text"
        }, CancellationToken.None);
        Assert.True(connected.Connected);
        ollama.ModelsAvailable = false;
        var disconnected = await settings.TestAsync(new OllamaConnectionTestRequest
        {
            BaseUrl = "http://localhost:11434", Model = "qwen2.5:7b", EmbeddingModel = "nomic-embed-text"
        }, CancellationToken.None);
        Assert.False(disconnected.Connected);
    }

    /// <summary>Indexiert öffentliche Seiten, ersetzt alte Abschnitte und findet Treffer samt Quelle wieder.</summary>
    [Fact]
    public async Task KnowledgeRefreshIndexesPagesAndSearchReturnsSources()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        SeedAdministrator(db, organizationId, actorId);
        await db.SaveChangesAsync();
        var ollama = new FakeOllamaClient { EmbedHandler = _ => [1f, 0f, 0f] };
        var settings = new OllamaSettingsService(db, ollama);
        await settings.UpdateAsync(organizationId, actorId, new OllamaSettingsUpdateRequest
        {
            IsEnabled = true, BaseUrl = "http://localhost:11434", Model = "qwen2.5:7b", EmbeddingModel = "nomic-embed-text",
            Sources = [new AssistantWebSourceRequest { Name = "HSV-Website", Url = "https://www.holzschwanger-sv.de", IsEnabled = true }]
        }, CancellationToken.None);
        var crawler = new FakeCrawler();
        crawler.PagesByUrl["https://www.holzschwanger-sv.de"] =
        [
            new CrawledPage("https://www.holzschwanger-sv.de/termine", "Termine",
                "Die erste Mannschaft spielt am Sonntag, 17. Januar, um 14:00 Uhr gegen den Nachbarverein.")
        ];
        var knowledge = new AssistantKnowledgeService(db, settings, ollama, crawler);

        var refreshed = await knowledge.RefreshAsync(organizationId, null, CancellationToken.None);
        Assert.Equal(1, refreshed.SourcesUpdated);
        Assert.Equal(1, refreshed.PagesIndexed);
        Assert.True(refreshed.ChunksIndexed > 0);
        Assert.Empty(refreshed.Errors);
        var source = await db.AssistantWebSources.AsNoTracking().SingleAsync();
        Assert.NotNull(source.LastIndexedAt);
        Assert.Null(source.LastIndexError);

        var results = await knowledge.SearchAsync(organizationId, "Wann spielt die erste Mannschaft?", CancellationToken.None);
        var hit = Assert.Single(results);
        Assert.Equal("HSV-Website: Termine", hit.Title);
        Assert.Equal("https://www.holzschwanger-sv.de/termine", hit.Url);
        Assert.Contains("14:00", hit.Snippet);
    }

    /// <summary>Übergibt sichtbare Vereinsdaten und Suchtreffer an Ollama, nennt Quellen und speichert das Gespräch nicht.</summary>
    [Fact]
    public async Task AssistantAnswersWithSourcesWithoutPersistingConversation()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        SeedAdministrator(db, organizationId, actorId);
        SeedMember(db, organizationId, memberId, "Anna", "Becker");
        db.MemberAccounts.Add(new MemberAccount
        {
            MemberAccountId = accountId, OrganizationId = organizationId, MemberId = memberId,
            Email = "anna@example.invalid", NormalizedEmail = "ANNA@EXAMPLE.INVALID", VerifiedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        var ollama = new FakeOllamaClient
        {
            EmbedHandler = _ => [1f, 0f],
            ChatHandler = messages =>
            {
                Assert.Contains(messages, message => message.Role == "system" && message.Content.Contains("Anna Becker"));
                Assert.Contains(messages, message => message.Role == "system" && message.Content.Contains("HSV-Website"));
                Assert.Contains(messages, message => message.Role == "user" && message.Content == "Wann spielt die Erste?");
                return "Laut FuPa am Sonntag um 14:00 Uhr.";
            }
        };
        var settings = new OllamaSettingsService(db, ollama);
        await settings.UpdateAsync(organizationId, actorId, new OllamaSettingsUpdateRequest
        {
            IsEnabled = true, BaseUrl = "http://localhost:11434", Model = "qwen2.5:7b", EmbeddingModel = "nomic-embed-text",
            Sources = [new AssistantWebSourceRequest { Name = "HSV-Website", Url = "https://www.holzschwanger-sv.de", IsEnabled = true }]
        }, CancellationToken.None);
        var crawler = new FakeCrawler();
        crawler.PagesByUrl["https://www.holzschwanger-sv.de"] =
            [new CrawledPage("https://www.holzschwanger-sv.de/termine", "Spielplan", "Die erste Mannschaft spielt am Sonntag um 14:00 Uhr.")];
        var knowledge = new AssistantKnowledgeService(db, settings, ollama, crawler);
        await knowledge.RefreshAsync(organizationId, null, CancellationToken.None);
        var assistant = new MemberAssistantService(db, settings, ollama, knowledge,
            new MemberPortalService(db), new EventService(db), new MeetingService(db),
            new CourseService(db, new NoopEmailSender()), new MemberFileService(db), new ForumService(db));

        Assert.True(await assistant.IsAvailableAsync(accountId, CancellationToken.None));
        var auditCountBefore = await db.AuditEntries.CountAsync();
        var chunkCountBefore = await db.AssistantKnowledgeChunks.CountAsync();
        var response = await assistant.AskAsync(accountId, new AssistantChatRequest
        {
            Question = "Wann spielt die Erste?",
            History = [new AssistantChatMessage("user", "Hallo"), new AssistantChatMessage("assistant", "Guten Tag.")]
        }, CancellationToken.None);
        Assert.Contains("Sonntag", response.Answer);
        var source = Assert.Single(response.Sources);
        Assert.Equal("https://www.holzschwanger-sv.de/termine", source.Url);
        Assert.True(source.External);
        Assert.Equal(auditCountBefore, await db.AuditEntries.CountAsync());
        Assert.Equal(chunkCountBefore, await db.AssistantKnowledgeChunks.CountAsync());
    }

    /// <summary>Übersetzt Fragen ohne Mitgliedsdaten in Filter, verwirft Unbekanntes und liefert eine Zusammenfassung.</summary>
    [Fact]
    public async Task FilterSuggestionParsesValidatedFieldsAndSummary()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        SeedAdministrator(db, organizationId, actorId);
        await db.SaveChangesAsync();
        var ollama = new FakeOllamaClient
        {
            ChatHandler = messages =>
            {
                Assert.Equal(2, messages.Count);
                Assert.Equal("system", messages[0].Role);
                Assert.Contains("entryDateFrom", messages[0].Content);
                Assert.DoesNotContain("Anna", messages[0].Content + messages[1].Content);
                return "```json\n{\"status\":[\"Active\",\"Unbekannt\"],\"memberType\":[\"Person\"],\"hasNoBankAccount\":true,\"entryDateFrom\":\"2024-01-01\",\"entryDateTo\":\"2024-12-31\",\"accessStatus\":\"Quatsch\",\"extra\":\"ignoriert\"}\n```";
            }
        };
        var settings = new OllamaSettingsService(db, ollama);
        await settings.UpdateAsync(organizationId, actorId, new OllamaSettingsUpdateRequest
        {
            IsEnabled = true, BaseUrl = "http://localhost:11434", Model = "qwen2.5:7b", EmbeddingModel = "nomic-embed-text"
        }, CancellationToken.None);
        var service = new MemberFilterSuggestionService(settings, ollama);

        var result = await service.SuggestAsync(organizationId,
            "aktive Personen ohne Bankverbindung, die 2024 eingetreten sind", CancellationToken.None);
        Assert.Equal(["Active"], result.Status!);
        Assert.Equal(["Person"], result.MemberType!);
        Assert.True(result.HasNoBankAccount);
        Assert.Null(result.AccessStatus);
        Assert.Equal(new DateOnly(2024, 1, 1), result.EntryDateFrom);
        Assert.Equal(new DateOnly(2024, 12, 31), result.EntryDateTo);
        Assert.Contains("Aktiv", result.Summary);
        Assert.Contains("Ohne Bankverbindung", result.Summary);
        Assert.Contains("Eintritt ab 01.01.2024", result.Summary);
    }

    /// <summary>Meldet deaktivierte Anbindung, nicht auswertbare Antworten und Dienstfehler einheitlich als Nichtverfügbarkeit.</summary>
    [Fact]
    public async Task FilterSuggestionRejectsDisabledAndUnparseableAnswers()
    {
        await using var db = CreateDatabase();
        var organizationId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        SeedOrganization(db, organizationId);
        SeedAdministrator(db, organizationId, actorId);
        await db.SaveChangesAsync();
        var ollama = new FakeOllamaClient();
        var settings = new OllamaSettingsService(db, ollama);
        var service = new MemberFilterSuggestionService(settings, ollama);
        await Assert.ThrowsAsync<OllamaUnavailableException>(() =>
            service.SuggestAsync(organizationId, "aktive Mitglieder", CancellationToken.None));

        await settings.UpdateAsync(organizationId, actorId, new OllamaSettingsUpdateRequest
        {
            IsEnabled = true, BaseUrl = "http://localhost:11434", Model = "qwen2.5:7b", EmbeddingModel = "nomic-embed-text"
        }, CancellationToken.None);
        ollama.ChatHandler = _ => "Das ist kein JSON";
        await Assert.ThrowsAsync<OllamaUnavailableException>(() =>
            service.SuggestAsync(organizationId, "aktive Mitglieder", CancellationToken.None));
        ollama.ChatHandler = _ => "{}";
        var empty = await service.SuggestAsync(organizationId, "Hallo", CancellationToken.None);
        Assert.Equal("Keine Filter erkannt.", empty.Summary);
        Assert.Null(empty.Status);
    }

    /// <summary>Erstellt eine isolierte In-Memory-Datenbank für einen Testfall.</summary>
    private static WeVereinDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<WeVereinDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    /// <summary>Legt eine Organisation im Testkontext an.</summary>
    private static void SeedOrganization(WeVereinDbContext db, Guid organizationId) =>
        db.Organizations.Add(new Organization
        {
            OrganizationId = organizationId, Name = "SV Musterstadt", TimeZone = "Europe/Berlin",
            CreatedAt = DateTimeOffset.UtcNow
        });

    /// <summary>Legt ein Administrationskonto für Protokollverweise an.</summary>
    private static void SeedAdministrator(WeVereinDbContext db, Guid organizationId, Guid administratorId) =>
        db.Users.Add(new Administrator
        {
            Id = administratorId, OrganizationId = organizationId, UserName = "admin@example.invalid",
            Email = "admin@example.invalid", FirstName = "Anna", LastName = "Becker", Status = "Active"
        });

    /// <summary>Legt ein aktives Mitglied im Testkontext an.</summary>
    private static void SeedMember(WeVereinDbContext db, Guid organizationId, Guid memberId, string firstName, string lastName) =>
        db.Members.Add(new Member
        {
            MemberId = memberId, OrganizationId = organizationId, MemberType = "Person",
            FirstName = firstName, LastName = lastName, PrimaryEmail = "anna@example.invalid",
            Status = "Active", EntryDate = new DateOnly(2020, 1, 1)
        });

    /// <summary>Simuliert den lokalen Modelldienst ohne HTTP-Aufrufe.</summary>
    private sealed class FakeOllamaClient : IOllamaClient
    {
        public bool ModelsAvailable { get; set; } = true;
        public Func<string, float[]> EmbedHandler { get; set; } = _ => [1f, 0f, 0f];
        public Func<IReadOnlyList<OllamaChatMessage>, string>? ChatHandler { get; set; }
        public List<IReadOnlyList<OllamaChatMessage>> ChatCalls { get; } = [];

        public Task<bool> CheckModelsAsync(string baseUrl, string model, string embeddingModel, CancellationToken cancellationToken) =>
            Task.FromResult(ModelsAvailable);

        public Task<string> ChatAsync(string baseUrl, string model, IReadOnlyList<OllamaChatMessage> messages, CancellationToken cancellationToken)
        {
            ChatCalls.Add(messages);
            return Task.FromResult(ChatHandler?.Invoke(messages) ?? "Antwort");
        }

        public Task<float[]> EmbedAsync(string baseUrl, string model, string input, CancellationToken cancellationToken) =>
            Task.FromResult(EmbedHandler(input));
    }

    /// <summary>Liefert vorgegebene Seiten unabhängig von der Startadresse.</summary>
    private sealed class FakeCrawler : IWebCrawler
    {
        public Dictionary<string, IReadOnlyList<CrawledPage>> PagesByUrl { get; } = [];

        public Task<IReadOnlyList<CrawledPage>> CrawlAsync(string startUrl, int maxPages, CancellationToken cancellationToken) =>
            Task.FromResult(PagesByUrl.GetValueOrDefault(startUrl) ?? (IReadOnlyList<CrawledPage>)[]);
    }

    /// <summary>Nimmt E-Mail-Aufrufe im Test ohne Versand entgegen.</summary>
    private sealed class NoopEmailSender : IEmailSender
    {
        public Task SendAsync(Guid organizationId, string recipientEmail, string subject, string body, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
