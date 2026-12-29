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

/// <summary>Implementiert getrennte Passwort-Reset-Abläufe für Administrationskonten und Mitgliederzugänge. Der Versand erfolgt asynchron über die Warteschlange, damit die Antwort nicht vom Kontobestand abhängt.</summary>
public sealed class PasswordResetService(
    WeVereinDbContext db,
    UserManager<Administrator> userManager,
    IPasswordResetMailQueue mailQueue,
    ILogger<PasswordResetService> logger) : IPasswordResetService
{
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
        await IssueTokenAsync(administrator.OrganizationId, PasswordResetAccountTypes.Administrator, administrator.Id,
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
        await IssueTokenAsync(account.OrganizationId, PasswordResetAccountTypes.Member, account.MemberAccountId,
            account.Email, isAdministrator: false, cancellationToken);
    }

    /// <summary>Bestätigt einen neuen Passwort-Hash für ein Administrationskonto.</summary>
    public async Task<bool> ConfirmAdministratorAsync(string token, string password, CancellationToken cancellationToken)
    {
        if (!PasswordPolicy.IsValid(password)) throw new ArgumentException(PasswordPolicy.Message);
        var existing = await FindTokenAsync(token, PasswordResetAccountTypes.Administrator, cancellationToken);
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
        var existing = await FindTokenAsync(token, PasswordResetAccountTypes.Member, cancellationToken);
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

    /// <summary>Speichert einen neuen Reset-Token, ersetzt einen bisherigen und plant den Versand ein. Ist die Warteschlange voll, verwirft die Methode den Token, ohne die Antwort zu verändern.</summary>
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
        if (mailQueue.TryEnqueue(new PasswordResetMailJob(organizationId, accountType, accountId, email, token, isAdministrator)))
            return;
        logger.LogWarning("Passwort-Reset-Versand konnte nicht eingeplant werden, weil die Warteschlange voll ist.");
        var issued = await db.PasswordResetTokens.Where(item =>
            item.OrganizationId == organizationId && item.AccountType == accountType && item.AccountId == accountId)
            .ToListAsync(cancellationToken);
        db.PasswordResetTokens.RemoveRange(issued);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Erzeugt einen nicht erratbaren Klartext-Token.</summary>
    private static string CreateToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>Bildet den SHA-256-Hash eines Reset-Tokens für die Speicherung.</summary>
    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
