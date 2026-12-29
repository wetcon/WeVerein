using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Enthält die Kennungen der Kontoarten, die Passwort-Reset-Token und Versandaufträge einem Anmeldebereich zuordnen.</summary>
public static class PasswordResetAccountTypes
{
    /// <summary>Kontoart für Administrationskonten der Vereinsverwaltung.</summary>
    public const string Administrator = "Administrator";

    /// <summary>Kontoart für Mitgliederzugänge im Mitgliederbereich.</summary>
    public const string Member = "MemberAccount";
}

/// <summary>Beschreibt einen eingeplanten Versand eines Passwort-Reset-Links mit allen Angaben, die der Versender benötigt.</summary>
public sealed record PasswordResetMailJob(
    Guid OrganizationId,
    string AccountType,
    Guid AccountId,
    string Email,
    string Token,
    bool IsAdministrator);

/// <summary>Reiht Passwort-Reset-Versände ein, damit Anforderungen nicht auf den SMTP-Versand warten.</summary>
public interface IPasswordResetMailQueue
{
    /// <summary>Plant einen Versand ein; liefert false, wenn die Warteschlange keinen Platz mehr hat.</summary>
    bool TryEnqueue(PasswordResetMailJob job);

    /// <summary>Liefert eingeplante Versände in Reihenfolge, bis die Anwendung beendet wird.</summary>
    IAsyncEnumerable<PasswordResetMailJob> ReadAllAsync(CancellationToken cancellationToken);
}

/// <summary>Hält eingeplante Passwort-Reset-Versände begrenzt im Speicher. Ein Neustart verwirft offene Aufträge; die zugehörigen Token laufen nach 60 Minuten ab.</summary>
public sealed class PasswordResetMailQueue : IPasswordResetMailQueue
{
    private readonly Channel<PasswordResetMailJob> channel;

    /// <summary>Erstellt eine Warteschlange mit begrenzter Kapazität, die bei voller Auslastung neue Aufträge ablehnt.</summary>
    public PasswordResetMailQueue(int capacity = 500)
    {
        channel = Channel.CreateBounded<PasswordResetMailJob>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });
    }

    /// <summary>Legt den Auftrag ohne Warten in die Warteschlange, sofern Platz ist.</summary>
    public bool TryEnqueue(PasswordResetMailJob job) => channel.Writer.TryWrite(job);

    /// <summary>Liefert die Aufträge fortlaufend an den Hintergrunddienst aus.</summary>
    public IAsyncEnumerable<PasswordResetMailJob> ReadAllAsync(CancellationToken cancellationToken) =>
        channel.Reader.ReadAllAsync(cancellationToken);

    /// <summary>Entnimmt den nächsten Auftrag ohne Warten; dient der Verarbeitung in Tests.</summary>
    public bool TryRead([MaybeNullWhen(false)] out PasswordResetMailJob job) => channel.Reader.TryRead(out job);
}

/// <summary>Versendet Passwort-Reset-Links über die effektive SMTP-Konfiguration und protokolliert jeden Versuch maskiert.</summary>
public sealed class PasswordResetMailSender(
    WeVereinDbContext db,
    IEmailSender emailSender,
    ISmtpSettingsService smtpSettings,
    IWebHostEnvironment environment,
    ILogger<PasswordResetMailSender> logger,
    INotificationEmailService? notifications = null)
{
    private const string MaskedLink = "[Link geschwärzt]";

    /// <summary>Versendet einen eingeplanten Reset-Link; jeder Fehler wird protokolliert, entfernt die Token des Kontos und wirft nicht nach außen.</summary>
    public async Task SendAsync(PasswordResetMailJob job, CancellationToken cancellationToken)
    {
        var notificationType = job.IsAdministrator ? "AdministrationPasswordReset" : "MemberPasswordReset";
        var defaultSubject = job.IsAdministrator
            ? "Passwort für Ihr Administrationskonto zurücksetzen"
            : "Passwort für Ihren Mitgliederzugang zurücksetzen";
        var log = new EmailLog
        {
            EmailLogId = Guid.NewGuid(),
            OrganizationId = job.OrganizationId,
            Recipient = job.Email,
            Subject = defaultSubject,
            SentAt = DateTimeOffset.UtcNow,
            Status = "Sent",
            Module = job.IsAdministrator ? "administration" : "member-portal",
            RelatedEntityType = job.AccountType,
            RelatedEntityId = job.AccountId,
            Body = BuildMessage(job.IsAdministrator, MaskedLink)
        };
        try
        {
            var values = await BuildResetValuesAsync(job, cancellationToken);
            var maskedValues = new Dictionary<string, string>(values, StringComparer.Ordinal) { ["Link"] = MaskedLink };
            var (logSubject, logBody) = notifications is null
                ? (defaultSubject, BuildMessage(job.IsAdministrator, MaskedLink))
                : await notifications.ResolveAsync(job.OrganizationId, notificationType, maskedValues,
                    defaultSubject, BuildMessage(job.IsAdministrator, MaskedLink), cancellationToken);
            log.Subject = logSubject;
            log.Body = logBody;

            var link = await BuildLinkAsync(job.OrganizationId, job.Token, job.IsAdministrator, cancellationToken);
            values["Link"] = link.ToString();
            var (subject, body) = notifications is null
                ? (defaultSubject, BuildMessage(job.IsAdministrator, link.ToString()))
                : await notifications.ResolveAsync(job.OrganizationId, notificationType, values,
                    defaultSubject, BuildMessage(job.IsAdministrator, link.ToString()), cancellationToken);
            await emailSender.SendAsync(job.OrganizationId, job.Email, subject, body, cancellationToken);
            db.EmailLogs.Add(log);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Passwort-Reset-E-Mail fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            log.Status = "Failed";
            log.ErrorMessage = exception.Message.Length <= 1000 ? exception.Message : exception.Message[..1000];
            db.EmailLogs.Add(log);
            var tokens = await db.PasswordResetTokens.Where(item =>
                item.OrganizationId == job.OrganizationId && item.AccountType == job.AccountType &&
                item.AccountId == job.AccountId).ToListAsync(cancellationToken);
            db.PasswordResetTokens.RemoveRange(tokens);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Ermittelt Empfänger- und Organisationsdaten für die Platzhalter der Passwort-Reset-Mail.</summary>
    private async Task<Dictionary<string, string>> BuildResetValuesAsync(PasswordResetMailJob job, CancellationToken cancellationToken)
    {
        var organizationName = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == job.OrganizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var values = NotificationPlaceholderValues.Create(organizationName, job.Email);
        if (job.AccountType == PasswordResetAccountTypes.Administrator)
        {
            var administrator = await db.Users.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == job.OrganizationId && item.Id == job.AccountId, cancellationToken);
            if (administrator is not null)
                NotificationPlaceholderValues.SetPerson(values, administrator.FirstName, administrator.LastName,
                    null, administrator.Email ?? job.Email, displayName: string.Join(" ",
                        new[] { administrator.FirstName, administrator.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))));
        }
        else
        {
            var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == job.OrganizationId && item.MemberAccountId == job.AccountId, cancellationToken);
            if (account is not null)
            {
                values["E-Mail"] = account.Email;
                var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                    item.OrganizationId == job.OrganizationId && item.MemberId == account.MemberId, cancellationToken);
                if (member is not null) NotificationPlaceholderValues.SetMember(values, member);
            }
        }
        return values;
    }

    /// <summary>Erzeugt den öffentlichen Reset-Link aus der SMTP-Basis-URL der Organisation.</summary>
    private async Task<Uri> BuildLinkAsync(Guid organizationId, string token, bool isAdministrator, CancellationToken cancellationToken)
    {
        var settings = await smtpSettings.GetEffectiveAsync(organizationId, cancellationToken);
        if (!Uri.TryCreate(settings.PublicBaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps &&
                !(environment.IsDevelopment() && baseUri.IsLoopback && baseUri.Scheme == Uri.UriSchemeHttp)) ||
            !string.IsNullOrEmpty(baseUri.UserInfo) || !string.IsNullOrEmpty(baseUri.Query) ||
            !string.IsNullOrEmpty(baseUri.Fragment))
            throw new SmtpConfigurationException("Die SMTP-Konfiguration oder die öffentliche HTTPS-Adresse ist unvollständig.");
        var path = isAdministrator
            ? $"/?passwort-zuruecksetzen={Uri.EscapeDataString(token)}"
            : $"/?mitgliederbereich=1&passwort-zuruecksetzen={Uri.EscapeDataString(token)}";
        return new Uri(baseUri, path);
    }

    /// <summary>Formatiert den Mailtext mit echtem Link beziehungsweise maskiertem Platzhalter.</summary>
    private static string BuildMessage(bool isAdministrator, string link) =>
        $"Guten Tag,\n\nfür Ihr {(isAdministrator ? "Administrationskonto" : "Mitgliederkonto")} wurde ein Link zum Zurücksetzen des Passworts angefordert.\n\n" +
        $"Öffnen Sie den folgenden einmalig gültigen Link:\n{link}\n\n" +
        "Der Link ist 60 Minuten gültig und kann nur einmal verwendet werden.\n\n" +
        "Wenn Sie diese Anforderung nicht gestellt haben, ignorieren Sie diese Nachricht.";
}

/// <summary>Verarbeitet eingeplante Passwort-Reset-Versände im Hintergrund, jeweils in einem eigenen Datenbankbereich.</summary>
public sealed class PasswordResetMailWorker(
    IPasswordResetMailQueue queue,
    IServiceScopeFactory scopeFactory,
    ILogger<PasswordResetMailWorker> logger) : BackgroundService
{
    /// <summary>Wartet auf eingeplante Versände und führt jeden Auftrag mit einem eigenen Dienstbereich aus.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PasswordResetMailSender>().SendAsync(job, stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Passwort-Reset-Versand konnte nicht verarbeitet werden.");
            }
        }
    }
}
