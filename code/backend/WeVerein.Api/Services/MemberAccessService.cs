using System.Security.Cryptography;
using System.Text;
using System.Net.Mail;
using System.Net.Sockets;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Verarbeitet organisationsgebundene Einladungen und persönliche Mitgliedersitzungen.</summary>
public sealed class MemberAccessService(
    WeVereinDbContext db,
    IMemberInvitationSender sender,
    INotificationEmailService? notifications = null) : IMemberAccessService
{
    private static readonly PasswordHasher<MemberAccount> Hasher = new();
    private static readonly MemberAccount Dummy = new() { Email = "dummy", NormalizedEmail = "DUMMY" };
    private static readonly string DummyHash = Hasher.HashPassword(Dummy, "unbekanntesPasswort123!");
    private const int MemberLockoutAttempts = 5;
    private const int MemberLockoutMinutes = 15;

    /// <summary>Zeigt den gespeicherten Status ohne Einladungstoken oder Passwort.</summary>
    public async Task<MemberAccessResponse?> GetAsync(Guid organizationId, Guid memberId, CancellationToken cancellationToken)
    {
        var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        return account is null ? null : new(memberId, account.Email,
            account.IsBlocked ? "Blocked" : account.VerifiedAt is not null ? "Active" :
            account.InvitationHash is null ? "InvitationRequired" : "Invited");
    }

    /// <summary>Filtert bestehende Zugänge nach Sperrung und Verifikationsstatus.</summary>
    public async Task<IReadOnlyList<MemberAccessResponse>> ListAsync(Guid organizationId, string? status, CancellationToken cancellationToken)
    {
        if (status is not (null or "" or "InvitationRequired" or "Invited" or "Active" or "Blocked"))
            throw new ArgumentException("Der Zugangsstatus ist ungültig.");
        var accounts = await db.MemberAccounts.AsNoTracking().Where(item => item.OrganizationId == organizationId &&
            db.Members.Any(member => member.OrganizationId == organizationId && member.MemberId == item.MemberId && !member.IsDeleted))
            .OrderBy(item => item.Email).ToListAsync(cancellationToken);
        return accounts.Select(item => new MemberAccessResponse(item.MemberId, item.Email,
                item.IsBlocked ? "Blocked" : item.VerifiedAt is not null ? "Active" :
                item.InvitationHash is null ? "InvitationRequired" : "Invited"))
            .Where(item => string.IsNullOrEmpty(status) || item.Status == status).ToArray();
    }

    /// <summary>Speichert und versendet ein zeitlich begrenztes, einmaliges Einladungstoken.</summary>
    public async Task<bool> InviteAsync(Guid organizationId, Guid actorId, Guid memberId, CancellationToken cancellationToken)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        string email;
        Guid accountId;
        await using (var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken))
        {
            var member = await db.Members.SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
                item.MemberId == memberId && !item.IsDeleted, cancellationToken);
            if (member is null) return false;
            email = member.PrimaryEmail?.Trim() ?? "";
            if (!System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email || email.Length > 320)
                throw new ArgumentException("Im Mitgliederprofil muss eine gültige E-Mail-Adresse hinterlegt sein.");
            var normalized = email.ToUpperInvariant();
            if (await db.MemberAccounts.AnyAsync(item => item.NormalizedEmail == normalized &&
                (item.OrganizationId != organizationId || item.MemberId != memberId), cancellationToken))
                throw new DfbNetImportConflictException("Für diese E-Mail-Adresse besteht bereits ein Mitgliederzugang.");
            var account = await db.MemberAccounts.SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
            if (account is not null && (account.IsBlocked || account.VerifiedAt is not null))
                throw new DfbNetImportConflictException("Für dieses Mitglied besteht bereits ein aktiver oder gesperrter Zugang.");
            if (account is null)
            {
                account = new MemberAccount { MemberAccountId = Guid.NewGuid(), OrganizationId = organizationId,
                    MemberId = memberId, Email = email, NormalizedEmail = normalized };
                db.MemberAccounts.Add(account);
            }
            account.Email = email;
            account.NormalizedEmail = normalized;
            account.InvitationHash = Hash(token);
            account.InvitationExpiresAt = DateTimeOffset.UtcNow.AddDays(1);
            accountId = account.MemberAccountId;
            Audit(organizationId, actorId, account.MemberAccountId, "MemberInvited");
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        var logContent = await BuildInvitationLogContentAsync(organizationId, accountId, email, cancellationToken);
        try
        {
            await sender.SendAsync(organizationId, email, token, cancellationToken);
            await AddInvitationLogAsync(organizationId, accountId, email, "Sent", null, logContent, cancellationToken);
        }
        catch (Exception exception) when (exception is SmtpException or SmtpConfigurationException or IOException or SocketException or TimeoutException or InvalidOperationException)
        {
            await AddInvitationLogAsync(organizationId, accountId, email, "Failed", exception.Message, logContent, CancellationToken.None);
            await ClearUndeliveredInvitationAsync(organizationId, actorId, memberId, Hash(token));
            throw;
        }
        return true;
    }

    /// <summary>Versendet einen neuen Einladungslink und sperrt den bisherigen Zugang samt bestehender Sitzungen.</summary>
    public async Task<bool> ResendInvitationAsync(Guid organizationId, Guid actorId, Guid memberId, CancellationToken cancellationToken)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        string email;
        Guid accountId;
        await using (var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken))
        {
            var member = await db.Members.SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
                item.MemberId == memberId && !item.IsDeleted, cancellationToken);
            if (member is null) return false;
            email = member.PrimaryEmail?.Trim() ?? "";
            if (!System.Net.Mail.MailAddress.TryCreate(email, out var address) || address.Address != email || email.Length > 320)
                throw new ArgumentException("Im Mitgliederprofil muss eine gültige E-Mail-Adresse hinterlegt sein.");
            var normalized = email.ToUpperInvariant();
            if (await db.MemberAccounts.AnyAsync(item => item.NormalizedEmail == normalized &&
                (item.OrganizationId != organizationId || item.MemberId != memberId), cancellationToken))
                throw new DfbNetImportConflictException("Für diese E-Mail-Adresse besteht bereits ein Mitgliederzugang.");
            var account = await db.MemberAccounts.SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
            if (account is null)
                throw new DfbNetImportConflictException("Für dieses Mitglied besteht noch kein Zugang. Bitte senden Sie eine Einladung.");
            if (account.IsBlocked)
                throw new DfbNetImportConflictException("Der Zugang ist gesperrt. Heben Sie die Sperre auf, bevor Sie einen neuen Link senden.");
            account.Email = email;
            account.NormalizedEmail = normalized;
            account.InvitationHash = Hash(token);
            account.InvitationExpiresAt = DateTimeOffset.UtcNow.AddDays(1);
            account.PasswordHash = null;
            account.VerifiedAt = null;
            account.SecurityStamp = Guid.NewGuid();
            accountId = account.MemberAccountId;
            Audit(organizationId, actorId, account.MemberAccountId, "MemberInvitationResent");
            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        }
        var logContent = await BuildInvitationLogContentAsync(organizationId, accountId, email, cancellationToken);
        try
        {
            await sender.SendAsync(organizationId, email, token, cancellationToken);
            await AddInvitationLogAsync(organizationId, accountId, email, "Sent", null, logContent, cancellationToken);
        }
        catch (Exception exception) when (exception is SmtpException or SmtpConfigurationException or IOException or SocketException or TimeoutException or InvalidOperationException)
        {
            await AddInvitationLogAsync(organizationId, accountId, email, "Failed", exception.Message, logContent, CancellationToken.None);
            throw;
        }
        return true;
    }

    /// <summary>Ermittelt den maskierten Protokollinhalt einer Mitgliedseinladung mit Vorlage oder Standardtext.</summary>
    private async Task<(string Subject, string Body)> BuildInvitationLogContentAsync(Guid organizationId, Guid accountId,
        string email, CancellationToken cancellationToken)
    {
        var organizationName = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == organizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken) ?? "Verein";
        var values = NotificationPlaceholderValues.Create(organizationName, email);
        var account = await db.MemberAccounts.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberAccountId == accountId, cancellationToken);
        if (account is not null)
        {
            var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item =>
                item.OrganizationId == organizationId && item.MemberId == account.MemberId, cancellationToken);
            if (member is not null) NotificationPlaceholderValues.SetMember(values, member);
        }
        values["E-Mail"] = email;
        if (string.IsNullOrWhiteSpace(values["Name"])) values["Name"] = email;
        values["Link"] = "[Link geschwärzt]";
        const string defaultSubject = "Einladung zum Mitgliederzugang";
        const string defaultBody = "Sie wurden zu einem persönlichen Mitgliederzugang eingeladen.\n\nÖffnen Sie den folgenden einmalig gültigen Link:\n[Link geschwärzt]\n\nWenn Sie keine Einladung erwarten, ignorieren Sie diese Nachricht.";
        return notifications is null
            ? (defaultSubject, defaultBody)
            : await notifications.ResolveAsync(organizationId, "MemberInvitation", values,
                defaultSubject, defaultBody, cancellationToken);
    }

    /// <summary>Protokolliert einen Einladungsversuch mit maskiertem Link im Modul member-portal.</summary>
    private async Task AddInvitationLogAsync(Guid organizationId, Guid accountId, string email, string status, string? error,
        (string Subject, string Body) content, CancellationToken cancellationToken)
    {
        db.EmailLogs.Add(new EmailLog
        {
            EmailLogId = Guid.NewGuid(), OrganizationId = organizationId, Module = "member-portal",
            Recipient = email, Subject = content.Subject, SentAt = DateTimeOffset.UtcNow,
            Status = status, RelatedEntityType = "MemberAccount", RelatedEntityId = accountId,
            Body = content.Body,
            ErrorMessage = error is null ? null : error.Length > 1000 ? error[..1000] : error
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Widerruft nach einem Versandfehler nur das unverändert fehlgeschlagene Einladungstoken.</summary>
    private async Task ClearUndeliveredInvitationAsync(Guid organizationId, Guid actorId, Guid memberId, string hash)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, CancellationToken.None);
        var account = await db.MemberAccounts.SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
            item.MemberId == memberId && item.InvitationHash == hash, CancellationToken.None);
        if (account is null) return;
        account.InvitationHash = null;
        account.InvitationExpiresAt = null;
        Audit(organizationId, actorId, account.MemberAccountId, "MemberInvitationFailed");
        await db.SaveChangesAsync(CancellationToken.None);
        if (transaction is not null) await transaction.CommitAsync(CancellationToken.None);
    }

    /// <summary>Sperrt den Zugang und invalidiert sowohl Einladungen als auch aktive Sitzungen.</summary>
    public async Task<bool> BlockAsync(Guid organizationId, Guid actorId, Guid memberId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var account = await db.MemberAccounts.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        if (account is null) return false;
        account.IsBlocked = true;
        account.EncryptedCalendarToken = null;
        db.PushDevices.RemoveRange(await db.PushDevices.Where(x => x.MemberAccountId == account.MemberAccountId).ToListAsync(cancellationToken));
        account.InvitationHash = null;
        account.InvitationExpiresAt = null;
        account.SecurityStamp = Guid.NewGuid();
        Audit(organizationId, actorId, account.MemberAccountId, "MemberAccessBlocked");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Hebt eine Sperre auf und verlangt bei noch nicht verifizierten Konten eine neue Einladung.</summary>
    public async Task<bool> UnblockAsync(Guid organizationId, Guid actorId, Guid memberId, CancellationToken cancellationToken)
    {
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId, cancellationToken);
        var account = await db.MemberAccounts.SingleOrDefaultAsync(item =>
            item.OrganizationId == organizationId && item.MemberId == memberId, cancellationToken);
        if (account is null) return false;
        if (!account.IsBlocked) throw new DfbNetImportConflictException("Der Zugang ist nicht gesperrt.");
        account.IsBlocked = false;
        account.SecurityStamp = Guid.NewGuid();
        Audit(organizationId, actorId, account.MemberAccountId, "MemberAccessUnblocked");
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Verifiziert das einmalige Token und speichert ein sicheres Passwort.</summary>
    public async Task<bool> AcceptAsync(AcceptMemberInvitationRequest request, CancellationToken cancellationToken)
    {
        if (!PasswordPolicy.IsValid(request.Password))
            throw new ArgumentException(PasswordPolicy.Message);
        var hash = Hash(request.Token);
        var organizationId = await db.MemberAccounts.AsNoTracking().Where(item => item.InvitationHash == hash)
            .Select(item => (Guid?)item.OrganizationId).SingleOrDefaultAsync(cancellationToken);
        if (organizationId is null) return false;
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, organizationId.Value, cancellationToken);
        var account = await db.MemberAccounts.SingleOrDefaultAsync(item => item.InvitationHash == hash, cancellationToken);
        if (account is null || account.IsBlocked || account.VerifiedAt is not null ||
            account.InvitationExpiresAt is null || account.InvitationExpiresAt <= DateTimeOffset.UtcNow)
            return false;
        var member = await db.Members.AsNoTracking().SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
            item.MemberId == account.MemberId && !item.IsDeleted, cancellationToken);
        if (member?.PrimaryEmail is null || !string.Equals(member.PrimaryEmail.Trim(), account.Email, StringComparison.OrdinalIgnoreCase))
            return false;
        account.PasswordHash = Hasher.HashPassword(account, request.Password);
        account.VerifiedAt = DateTimeOffset.UtcNow;
        account.InvitationHash = null;
        account.InvitationExpiresAt = null;
        account.SecurityStamp = Guid.NewGuid();
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Prüft Passwort und Kontostatus; je Konto und Adresse werden Fehlversuche begrenzt, andere Adressen bleiben unberührt.</summary>
    public async Task<MemberAccount?> AuthenticateAsync(MemberLoginRequest request, CancellationToken cancellationToken,
        string? ipAddress = null, string? device = null)
    {
        var normalized = request.Email.Trim().ToUpperInvariant();
        var account = await db.MemberAccounts.SingleOrDefaultAsync(item => item.NormalizedEmail == normalized, cancellationToken);
        if (account is null)
        {
            Hasher.VerifyHashedPassword(Dummy, DummyHash, request.Password);
            return null;
        }
        await using var transaction = await OrganizationWriteLock.BeginAsync(db, account.OrganizationId, cancellationToken);
        await db.Entry(account).ReloadAsync(cancellationToken);
        var valid = Hasher.VerifyHashedPassword(account, account.PasswordHash ?? DummyHash, request.Password) != PasswordVerificationResult.Failed;
        var lockedForAddress = await IsLockedForAddressAsync(account.MemberAccountId, ipAddress, cancellationToken);
        var allowed = !account.IsBlocked && account.VerifiedAt is not null && account.PasswordHash is not null &&
            !lockedForAddress &&
            await db.Members.AnyAsync(item => item.OrganizationId == account.OrganizationId && item.MemberId == account.MemberId &&
                !item.IsDeleted, cancellationToken);
        var succeeded = allowed && valid;
        db.MemberLoginEntries.Add(new MemberLoginEntry
        {
            MemberLoginEntryId = Guid.NewGuid(), OrganizationId = account.OrganizationId, MemberAccountId = account.MemberAccountId,
            OccurredAt = DateTimeOffset.UtcNow, Result = succeeded ? "Succeeded" : "Failed", IpAddress = ipAddress, Device = device
        });
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return succeeded ? account : null;
    }

    /// <summary>Prüft, ob eine Adresse seit dem letzten Erfolg dieses Kontos innerhalb der Sperrzeit die maximale Zahl an Fehlversuchen erreicht hat.</summary>
    private async Task<bool> IsLockedForAddressAsync(Guid memberAccountId, string? ipAddress, CancellationToken cancellationToken)
    {
        var windowStart = DateTimeOffset.UtcNow.AddMinutes(-MemberLockoutMinutes);
        var attempts = db.MemberLoginEntries.AsNoTracking().Where(item =>
            item.MemberAccountId == memberAccountId && item.IpAddress == ipAddress && item.OccurredAt > windowStart);
        var lastSuccess = await attempts.Where(item => item.Result == "Succeeded")
            .MaxAsync(item => (DateTimeOffset?)item.OccurredAt, cancellationToken);
        var since = lastSuccess is { } success && success > windowStart ? success : windowStart;
        var failures = await attempts.CountAsync(item => item.Result == "Failed" && item.OccurredAt > since, cancellationToken);
        return failures >= MemberLockoutAttempts;
    }

    /// <summary>Liefert ausschließlich Namen direkt zugeordneter Mitglieder des eigenen Vereins.</summary>
    public async Task<IReadOnlyList<MemberPayerDependentResponse>> DependentsAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await db.MemberAccounts.AsNoTracking().SingleAsync(item => item.MemberAccountId == accountId, cancellationToken);
        var members = await (from assignment in db.ContributionPayerAssignments.AsNoTracking()
            join member in db.Members.AsNoTracking() on new { assignment.OrganizationId, assignment.MemberId }
                equals new { member.OrganizationId, member.MemberId }
            where assignment.OrganizationId == account.OrganizationId && assignment.PayerMemberId == account.MemberId && !member.IsDeleted
            select new { member.FirstName, member.LastName, member.CompanyName }).ToListAsync(cancellationToken);
        return members.Select(member => new MemberPayerDependentResponse(member.CompanyName ??
            string.Join(" ", new[] { member.FirstName, member.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))))).ToArray();
    }

    /// <summary>Lädt nur die Zahlendenbeziehungen und Beitragsgruppen des angemeldeten Mitglieds.</summary>
    public async Task<MemberContributionOverviewResponse> ContributionOverviewAsync(Guid accountId, CancellationToken cancellationToken)
    {
        var account = await db.MemberAccounts.AsNoTracking().SingleAsync(item => item.MemberAccountId == accountId, cancellationToken);
        var assignment = await db.ContributionPayerAssignments.AsNoTracking().SingleOrDefaultAsync(item =>
            item.OrganizationId == account.OrganizationId && item.MemberId == account.MemberId, cancellationToken);
        string? payerName = null;
        if (assignment?.PayerMemberId is { } payerId)
        {
            var payer = await db.Members.AsNoTracking().SingleAsync(item =>
                item.OrganizationId == account.OrganizationId && item.MemberId == payerId, cancellationToken);
            payerName = payer.CompanyName ?? string.Join(" ", new[] { payer.FirstName, payer.LastName }.Where(part => !string.IsNullOrWhiteSpace(part)));
        }
        else if (assignment?.ExternalPayerId is { } externalId)
            payerName = await db.ExternalPayers.AsNoTracking().Where(item =>
                item.OrganizationId == account.OrganizationId && item.ExternalPayerId == externalId)
                .Select(item => item.Name).SingleAsync(cancellationToken);
        var contributions = await (from entry in db.ContributionGroupAssignments.AsNoTracking()
            join plan in db.ContributionGroups.AsNoTracking()
                on new { entry.OrganizationId, entry.ContributionGroupId } equals new { plan.OrganizationId, plan.ContributionGroupId }
            where entry.OrganizationId == account.OrganizationId && entry.MemberId == account.MemberId
            orderby entry.ValidFrom, plan.Name
            select new MemberContributionResponse(plan.Name, entry.ValidFrom, entry.ValidUntil)).ToListAsync(cancellationToken);
        var organization = await db.Organizations.AsNoTracking().Where(item => item.OrganizationId == account.OrganizationId)
            .Select(item => new { item.Name, item.TimeZone }).SingleOrDefaultAsync(cancellationToken);
        return new MemberContributionOverviewResponse(payerName, assignment?.ExternalPayerId is not null,
            await DependentsAsync(accountId, cancellationToken), contributions, organization?.TimeZone ?? "UTC", organization?.Name);
    }

    /// <summary>Erzeugt einen nicht rückführbaren Hash für das zufällige Einladungstoken.</summary>
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Protokolliert Einladungen und Sperrungen ohne Zugangsdaten.</summary>
    private void Audit(Guid organizationId, Guid actorId, Guid id, string action) =>
        db.AuditEntries.Add(new AuditEntry { AuditEntryId = Guid.NewGuid(), OrganizationId = organizationId,
            AdministratorId = actorId, EntityType = "MemberAccount", EntityId = id, Action = action,
            ChangeSummary = "Mitgliederzugang verwaltet.", OccurredAt = DateTimeOffset.UtcNow });
}
