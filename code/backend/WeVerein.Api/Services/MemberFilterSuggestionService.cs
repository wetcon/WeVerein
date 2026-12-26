using System.Globalization;
using System.Text.Json;
using WeVerein.Api.Contracts;
using WeVerein.Api.Services;

namespace WeVerein.Api.Services;

/// <summary>Übersetzt eine Frage der Mitgliederverwaltung über das lokale Modell in vorhandene Filterfelder.</summary>
public interface IMemberFilterSuggestionService
{
    /// <summary>Liefert die validierten Filterwerte und eine lesbare Zusammenfassung oder wirft bei nicht auswertbarer Antwort.</summary>
    Task<MemberFilterSuggestionResponse> SuggestAsync(
        Guid organizationId, string question, CancellationToken cancellationToken);
}

/// <summary>Ruft das lokale Modell ausschließlich mit Prompt und erlaubtem Filterschema auf und validiert die Antwort.</summary>
public sealed class MemberFilterSuggestionService(
    IOllamaSettingsService settingsService,
    IOllamaClient ollama) : IMemberFilterSuggestionService
{
    private static readonly HashSet<string> AllowedStatuses = ["Active", "Former"];
    private static readonly HashSet<string> AllowedMemberTypes = ["Person", "Company"];
    private static readonly HashSet<string> AllowedAccessStatuses =
        ["NoAccount", "InvitationRequired", "Invited", "Active", "Blocked", "WithoutActiveAccess"];

    /// <summary>Sendet den Prompt mit Systemvorgabe an Ollama und übernimmt ausschließlich zulässige Filterwerte.</summary>
    public async Task<MemberFilterSuggestionResponse> SuggestAsync(
        Guid organizationId, string question, CancellationToken cancellationToken)
    {
        var trimmed = question.Trim();
        if (trimmed.Length is 0 or > 500)
            throw new ArgumentException("Die Frage muss zwischen 1 und 500 Zeichen enthalten.", nameof(question));
        var settings = await settingsService.GetEffectiveAsync(organizationId, cancellationToken);
        if (settings is null || !settings.IsEnabled)
            throw new OllamaUnavailableException("Die Mitgliederfilterung per Frage ist nicht aktiviert.");

        var today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var systemPrompt = $$"""
Du übersetzt eine deutsche Frage in Filterfelder der Mitgliederliste. Du erhältst keine Mitgliedsdaten.
Antworte ausschließlich mit einem JSON-Objekt ohne Erklärung und ohne Markdown. Heute ist {{today}}.
Erlaubte Felder und Werte:
- "search": Text (nur wenn ausdrücklich nach Name, E-Mail, Nummer oder Suchbegriff gefragt ist), sonst null
- "status": Liste aus "Active" (aktiv, aktiv Mitglied) und/oder "Former" (ausgetreten, ehemalig), sonst null
- "memberType": Liste aus "Person" und/oder "Company" (Organisation, Firma), sonst null
- "accessStatus": einer der Werte "NoAccount", "InvitationRequired", "Invited", "Active", "Blocked", "WithoutActiveAccess", sonst null
- "hasNoBankAccount": true für "ohne Bankverbindung", false für "mit Bankverbindung", sonst null
- "entryDateFrom": Datum "YYYY-MM-DD" für Eintritt ab, sonst null
- "entryDateTo": Datum "YYYY-MM-DD" für Eintritt bis, sonst null
Setze nur Felder, die sich eindeutig aus der Frage ergeben. Erfinde keine Filter. Verwende bei Jahresangaben wie "2024 eingetreten" entryDateFrom "2024-01-01" und entryDateTo "2024-12-31". Gib bei fehlenden Filtern ein leeres JSON-Objekt zurück.
""";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        string response;
        try
        {
            response = await ollama.ChatAsync(settings.BaseUrl, settings.Model,
                [new OllamaChatMessage("system", systemPrompt), new OllamaChatMessage("user", trimmed)], timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OllamaUnavailableException("Der lokale Modelldienst hat nicht rechtzeitig geantwortet.");
        }
        catch (OllamaUnavailableException)
        {
            throw new OllamaUnavailableException("Der lokale Modelldienst ist nicht erreichbar.");
        }
        return ParseSuggestion(response);
    }

    /// <summary>Liest das JSON aus der Modellantwort und verwirft unbekannte Felder sowie ungültige Werte.</summary>
    private static MemberFilterSuggestionResponse ParseSuggestion(string response)
    {
        var json = ExtractJson(response);
        if (json is null)
            throw new OllamaUnavailableException("Die Modellantwort konnte nicht in Filter übersetzt werden.");
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw new OllamaUnavailableException("Die Modellantwort konnte nicht in Filter übersetzt werden.");
        }
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new OllamaUnavailableException("Die Modellantwort konnte nicht in Filter übersetzt werden.");
            string? search = null;
            string[]? statuses = null;
            string[]? memberTypes = null;
            string? accessStatus = null;
            bool? hasNoBankAccount = null;
            DateOnly? entryDateFrom = null;
            DateOnly? entryDateTo = null;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                var name = property.Name.ToLowerInvariant();
                switch (name)
                {
                    case "search":
                        if (property.Value.ValueKind == JsonValueKind.String)
                        {
                            var value = property.Value.GetString()?.Trim() ?? "";
                            if (value.Length is > 0 and <= 200) search = value;
                        }
                        break;
                    case "status":
                        statuses = ReadStringArray(property.Value, AllowedStatuses);
                        break;
                    case "membertype":
                        memberTypes = ReadStringArray(property.Value, AllowedMemberTypes);
                        break;
                    case "accessstatus":
                        if (property.Value.ValueKind == JsonValueKind.String)
                        {
                            var value = property.Value.GetString() ?? "";
                            if (AllowedAccessStatuses.Contains(value)) accessStatus = value;
                        }
                        break;
                    case "hasnobankaccount":
                        if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                            hasNoBankAccount = property.Value.GetBoolean();
                        break;
                    case "entrydatefrom":
                        entryDateFrom = ReadDate(property.Value);
                        break;
                    case "entrydateto":
                        entryDateTo = ReadDate(property.Value);
                        break;
                }
            }
            var summary = BuildSummary(search, statuses, memberTypes, accessStatus, hasNoBankAccount, entryDateFrom, entryDateTo);
            return new MemberFilterSuggestionResponse(
                search, statuses, memberTypes, accessStatus, hasNoBankAccount, entryDateFrom, entryDateTo, summary);
        }
    }

    /// <summary>Liest ein JSON-Array und übernimmt nur zulässige, eindeutige Zeichenketten.</summary>
    private static string[]? ReadStringArray(JsonElement element, HashSet<string> allowed)
    {
        if (element.ValueKind != JsonValueKind.Array) return null;
        var values = new List<string>();
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) continue;
            var value = item.GetString() ?? "";
            if (allowed.Contains(value) && !values.Contains(value, StringComparer.Ordinal)) values.Add(value);
        }
        return values.Count == 0 ? null : values.ToArray();
    }

    /// <summary>Liest ein Datum im Format YYYY-MM-DD und verwirft ungültige Angaben.</summary>
    private static DateOnly? ReadDate(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.String) return null;
        var value = element.GetString() ?? "";
        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date : null;
    }

    /// <summary>Schneidet aus der Antwort das JSON-Objekt zwischen optionalen Codezäunen heraus.</summary>
    private static string? ExtractJson(string response)
    {
        var start = response.IndexOf('{');
        var end = response.LastIndexOf('}');
        return start >= 0 && end > start ? response[start..(end + 1)] : null;
    }

    /// <summary>Erzeugt eine lesbare deutsche Zusammenfassung der erkannten Filter.</summary>
    private static string BuildSummary(
        string? search, string[]? statuses, string[]? memberTypes, string? accessStatus,
        bool? hasNoBankAccount, DateOnly? entryDateFrom, DateOnly? entryDateTo)
    {
        var parts = new List<string>();
        if (statuses is { Length: > 0 })
            parts.AddRange(statuses.Select(value => value == "Active" ? "Aktiv" : "Ausgetreten"));
        if (memberTypes is { Length: > 0 })
            parts.AddRange(memberTypes.Select(value => value == "Company" ? "Organisation" : "Person"));
        if (accessStatus is not null)
            parts.Add(accessStatus switch
            {
                "NoAccount" => "Kein Zugang",
                "InvitationRequired" => "Einladung erforderlich",
                "Invited" => "Eingeladen",
                "Active" => "Aktiver Zugang",
                "Blocked" => "Gesperrter Zugang",
                "WithoutActiveAccess" => "Ohne aktiven Zugang",
                _ => accessStatus
            });
        if (hasNoBankAccount is true) parts.Add("Ohne Bankverbindung");
        if (hasNoBankAccount is false) parts.Add("Mit Bankverbindung");
        if (entryDateFrom is { } from) parts.Add($"Eintritt ab {from.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}");
        if (entryDateTo is { } to) parts.Add($"Eintritt bis {to.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}");
        if (!string.IsNullOrWhiteSpace(search)) parts.Add($"Suche „{search}“");
        return parts.Count == 0 ? "Keine Filter erkannt." : string.Join(" · ", parts);
    }
}
