using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;

namespace WeVerein.Api.Services;

/// <summary>Fordert neutrale Passwort-Resets an und bestätigt einmalige Reset-Token je Anmeldebereich.</summary>
public interface IPasswordResetService
{
    /// <summary>Fordert für ein aktives Administrationskonto einen Reset-Link an; antwortet nicht über Kontobestand.</summary>
    Task RequestAdministratorAsync(string email, CancellationToken cancellationToken);

    /// <summary>Bestätigt den neuen Passwort-Hash eines Administrationskontos nach gültigem Reset-Token.</summary>
    Task<bool> ConfirmAdministratorAsync(string token, string password, CancellationToken cancellationToken);

    /// <summary>Fordert für einen aktiven Mitgliederzugang einen Reset-Link an; antwortet nicht über Kontobestand.</summary>
    Task RequestMemberAsync(string email, CancellationToken cancellationToken);

    /// <summary>Bestätigt den neuen Passwort-Hash eines Mitgliederzugangs nach gültigem Reset-Token.</summary>
    Task<bool> ConfirmMemberAsync(string token, string password, CancellationToken cancellationToken);
}

/// <summary>Implementiert getrennte Passwort-Reset-Abläufe für Administrationskonten und Mitgliederzugänge.</summary>
public sealed class PasswordResetService(
    WeVereinDbContext db,
    UserManager<Administrator> userManager,
    IEmailSender emailSender,
    ISmtpSettingsService smtpSettings,
    IWebHostEnvironment environment,
    ILogger<PasswordResetService> logger,
    INotificationEmailService? notifications = null) : IPasswordResetService
{
    private const string AdministratorAccountType = "Administrator";
    private const string MemberAccountType = "MemberAccount";
    private static readonly TimeSpan MinimumRequestInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(60);
    private static readonly PasswordHasher<MemberAccount> MemberHasher = new();

    /// <summary>Fordert einen Reset-Link an ein aktives Administrationskonto an.</summary>
    public async Task RequestAdministratorAsync(string email, CancellationToken cancellationToken)
    {
        var administrator = await userManager.FindByEmailAsync(email.Trim());
        if (administrator is null || administrator.Status != "Active" ||
            string.IsNullOrWhiteSpace(administrator.Email) || await userManager.IsLockedOutAsync(administrator))
            return;
        await IssueTokenAsync(administrator.OrganizationId, AdministratorAccountType, administrator.Id,
            administrator.Email, isAdministrator: true, cancellationToken);
    }

    /// <summary>Fordert einen Reset-Link an einen verifizierten, nicht gesperrten Mitgliederzugang an.</summary>
    public async Task RequestMemberAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = email.Trim().ToUpperInvariant();
        var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(
            item => item.NormalizedEmail == normalized, cancellationToken);
        if (account is null || account.IsBlocked || account.VerifiedAt is null ||
            account.LockedUntil > DateTimeOffset.UtcNow || string.IsNullOrWhiteSpace(account.Email))
            return;
        if (!await db.Members.AnyAsync(member => member.OrganizationId == account.OrganizationId &&
                member.MemberId == account.MemberId && !member.IsDeleted, cancellationToken))
            return;
        await IssueTokenAsync(account.OrganizationId, MemberAccountType, account.MemberAccountId,
            account.Email, isAdministrator: false, cancellationToken);
    }

    /// <summary>Bestätigt einen neuen Passwort-Hash für ein Administrationskonto.</summary>
    public async Task<bool> ConfirmAdministratorAsync(string token, string password, CancellationToken cancellationToken)
    {
        if (!PasswordPolicy.IsValid(password)) throw new ArgumentException(PasswordPolicy.Message);
        var existing = await FindTokenAsync(token, AdministratorAccountType, cancellationToken);
        if (existing is null) return false;
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, existing.OrganizationId, cancellationToken);
        var reset = await db.PasswordResetTokens.SingleOrDefaultAsync(
            item => item.PasswordResetTokenId == existing.PasswordResetTokenId, cancellationToken);
        if (reset is null || reset.ExpiresAt <= DateTimeOffset.UtcNow) return false;
        var administrator = await db.Users.SingleOrDefaultAsync(
            user => user.OrganizationId == reset.OrganizationId && user.Id == reset.AccountId, cancellationToken);
        if (administrator is null)
        {
            db.PasswordResetTokens.Remove(reset);
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            return false;
        }
        administrator.PasswordHash = userManager.PasswordHasher.HashPassword(administrator, password);
        administrator.SecurityStamp = Guid.NewGuid().ToString();
        administrator.AccessFailedCount = 0;
        administrator.LockoutEnd = null;
        db.PasswordResetTokens.Remove(reset);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Bestätigt einen neuen Passwort-Hash für einen Mitgliederzugang.</summary>
    public async Task<bool> ConfirmMemberAsync(string token, string password, CancellationToken cancellationToken)
    {
        if (!PasswordPolicy.IsValid(password)) throw new ArgumentException(PasswordPolicy.Message);
        var existing = await FindTokenAsync(token, MemberAccountType, cancellationToken);
        if (existing is null) return false;
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, existing.OrganizationId, cancellationToken);
        var reset = await db.PasswordResetTokens.SingleOrDefaultAsync(
            item => item.PasswordResetTokenId == existing.PasswordResetTokenId, cancellationToken);
        if (reset is null || reset.ExpiresAt <= DateTimeOffset.UtcNow) return false;
        var account = await db.MemberAccounts.SingleOrDefaultAsync(
            item => item.OrganizationId == reset.OrganizationId && item.MemberAccountId == reset.AccountId, cancellationToken);
        var memberAvailable = account is not null && account.VerifiedAt is not null &&
            await db.Members.AnyAsync(member => member.OrganizationId == reset.OrganizationId &&
                member.MemberId == account.MemberId && !member.IsDeleted, cancellationToken);
        if (account is null || !memberAvailable)
        {
            db.PasswordResetTokens.Remove(reset);
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            return false;
        }
        account.PasswordHash = MemberHasher.HashPassword(account, password);
        account.FailedLogins = 0;
        account.LockedUntil = null;
        account.SecurityStamp = Guid.NewGuid();
        db.PasswordResetTokens.Remove(reset);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Sucht einen Reset-Token ausschließlich anhand seines Hashes und der Kontoart.</summary>
    private Task<PasswordResetToken?> FindTokenAsync(string token, string accountType, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token)) return Task.FromResult<PasswordResetToken?>(null);
        var hash = HashToken(token);
        return db.PasswordResetTokens.AsNoTracking().SingleOrDefaultAsync(
            item => item.TokenHash == hash && item.AccountType == accountType, cancellationToken);
    }

    /// <summary>Erzeugt, speichert und versendet einen neuen Reset-Token und ersetzt einen bisherigen.</summary>
    private async Task IssueTokenAsync(
        Guid organizationId,
        string accountType,
        Guid accountId,
        string email,
        bool isAdministrator,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var token = CreateToken();
        await using (var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken))
        {
            var existing = await db.PasswordResetTokens.Where(item =>
                    item.OrganizationId == organizationId && item.AccountType == accountType &&
                    item.AccountId == accountId)
                .ToListAsync(cancellationToken);
            if (existing.Any(item => now - item.CreatedAt < MinimumRequestInterval)) return;
            if (existing.Count > 0) db.PasswordResetTokens.RemoveRange(existing);
            db.PasswordResetTokens.Add(new PasswordResetToken
            {
                PasswordResetTokenId = Guid.NewGuid(),
                OrganizationId = organizationId,
                AccountType = accountType,
                AccountId = accountId,
                TokenHash = HashToken(token),
                CreatedAt = now,
                ExpiresAt = now.Add(TokenLifetime)
            });
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        await SendResetAsync(organizationId, accountType, accountId, email, token, isAdministrator, cancellationToken);
    }

    /// <summary>Versendet die Reset-Mail und protokolliert Versandversuche mit maskiertem Link.</summary>
    private async Task SendResetAsync(
        Guid organizationId,
        string accountType,
        Guid accountId,
        string email,
        string token,
        bool isAdministrator,
        CancellationToken cancellationToken)
    {
        var notificationType = isAdministrator ? "AdministrationPasswordReset" : "MemberPasswordReset";
        var defaultSubject = isAdministrator
            ? "Passwort für Ihr Administrationskonto zurücksetzen"
            : "Passwort für Ihren Mitgliederzugang zurücksetzen";
        var values = await BuildResetValuesAsync(organizationId, accountType, accountId, email, cancellationToken);
        var maskedValues = new Dictionary<string, string>(values, StringComparer.Ordinal)
        {
            ["Link"] = "[Link geschwärzt]"
        };
        var maskedBody = BuildMessage(isAdministrator, "[Link geschwärzt]");
        var (logSubject, logBody) = notifications is null
            ? (defaultSubject, maskedBody)
            : await notifications.ResolveAsync(organizationId, notificationType, maskedValues,
                defaultSubject, maskedBody, cancellationToken);
        var log = new EmailLog
        {
            EmailLogId = Guid.NewGuid(),
            OrganizationId = organizationId,
            Recipient = email,
            Subject = logSubject,
            SentAt = DateTimeOffset.UtcNow,
            Status = "Sent",
            Module = isAdministrator ? "administration" : "member-portal",
            RelatedEntityType = accountType,
            RelatedEntityId = accountId,
            Body = logBody
        };
        try
        {
            var link = await BuildLinkAsync(organizationId, token, isAdministrator, cancellationToken);
            values["Link"] = link.ToString();
            var (subject, body) = notifications is null
                ? (defaultSubject, BuildMessage(isAdministrator, link.ToString()))
                : await notifications.ResolveAsync(organizationId, notificationType, values,
                    defaultSubject, BuildMessage(isAdministrator, link.ToString()), cancellationToken);
            await emailSender.SendAsync(organizationId, email, subject, body, cancellationToken);
            db.EmailLogs.Add(log);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is SmtpException or SmtpConfigurationException or IOException or SocketException or TimeoutException or InvalidOperationException)
        {
            logger.LogWarning("Passwort-Reset-E-Mail fehlgeschlagen: {ErrorType}", exception.GetType().Name);
            log.Status = "Failed";
            log.ErrorMessage = exception.Message.Length <= 1000 ? exception.Message : exception.Message[..1000];
            db.EmailLogs.Add(log);
            var tokens = await db.PasswordResetTokens.Where(item =>
                item.OrganizationId == organizationId && item.AccountType == accountType &&
                item.AccountId == accountId).ToListAsync(cancellationToken);
            db.PasswordResetTokens.RemoveRange(tokens);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Ermittelt Empfänger- und Organisationsdaten für die Platzhalter der Passwort-Reset-Mail.</summary>
    private async Task<Dictionary<string, string>> BuildResetValuesAsync(Guid organizationId, string accountType,
        Guid accountId, string email, CancellationToken cancellationToken)
    {
        var organizationName = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var values = NotificationPlaceholderValues.Create(organizationName, email);
        if (accountType == AdministratorAccountType)
        {
            var administrator = await db.Users.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.Id == accountId, cancellationToken);
            if (administrator is not null)
                NotificationPlaceholderValues.SetPerson(values, administrator.FirstName, administrator.LastName,
                    null, administrator.Email ?? email, displayName: string.Join(" ",
                        new[] { administrator.FirstName, administrator.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))));
        }
        else
        {
            var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberAccountId == accountId, cancellationToken);
            if (account is not null)
            {
                values["E-Mail"] = account.Email;
                var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                    item.OrganizationId == organizationId && item.MemberId == account.MemberId, cancellationToken);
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

    /// <summary>Erzeugt einen nicht erratbaren Klartext-Token.</summary>
    private static string CreateToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>Bildet den SHA-256-Hash eines Reset-Tokens für die Speicherung.</summary>
    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
