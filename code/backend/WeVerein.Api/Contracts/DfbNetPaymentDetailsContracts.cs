namespace WeVerein.Api.Contracts;

/// <summary>Zeigt eine importierte Bankverbindung und ihren zugeordneten Zahler.</summary>
public sealed record DfbNetBankAccountResponse(Guid Id, Guid? PayerMemberId, Guid? ExternalPayerId,
    string? Iban, string? AccountHolder, string? Bic, string? BankName,
    string Version);

/// <summary>Zeigt die Metadaten eines gespeicherten Mandatsformulars ohne Dateiinhalt.</summary>
public sealed record DfbNetMandateDocumentResponse(string FileName, string ContentType, DateTimeOffset UploadedAt);

/// <summary>Enthält das gespeicherte Mandatsformular für die geschützte Anzeige.</summary>
public sealed record DfbNetMandateDocumentContent(string FileName, string ContentType, byte[] Data);

/// <summary>Zeigt eine Mandatsreferenz, ihre Zuordnung und offene Prüfungen.</summary>
public sealed record DfbNetMandateResponse(Guid Id, Guid? PayerMemberId, Guid? ExternalPayerId, Guid? BankAccountId,
    string Reference, DateOnly? GrantedAt, DateOnly? ValidFrom, string Status, string? SourceIndicator, bool RequiresReview,
    string Version)
{
    /// <summary>Enthält die Metadaten des hochgeladenen Mandatsformulars, sofern vorhanden.</summary>
    public DfbNetMandateDocumentResponse? Document { get; init; }
}

/// <summary>Bestätigt die Änderung eines oder mehrerer Finanzfelder oder die Löschung eines Datensatzes anhand der angezeigten Version.</summary>
public sealed record DfbNetPaymentCorrectionRequest(string Version, string Field, string? Value, bool Confirmed)
{
    /// <summary>Enthält bei direkter Formularbearbeitung alle geänderten Felder für eine gemeinsame Prüfung.</summary>
    public IReadOnlyDictionary<string, string?>? Changes { get; init; }
}

/// <summary>Zeigt eine unveränderte Quellfassung einer früheren Übernahme.</summary>
public sealed record DfbNetSourceResponse(DateTimeOffset ImportedAt, IReadOnlyDictionary<string, string> Fields);

/// <summary>Fasst geschützte Bank-, Mandats- und historische Importdaten eines Mitglieds zusammen.</summary>
public sealed record DfbNetPaymentDetailsResponse(IReadOnlyList<DfbNetBankAccountResponse> Accounts,
    IReadOnlyList<DfbNetMandateResponse> Mandates, IReadOnlyList<DfbNetSourceResponse> Sources);
