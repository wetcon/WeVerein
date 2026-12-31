using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;

namespace WeVerein.Api.Services;

/// <summary>Stellt den eigenen Mitgliedsausweis und die öffentliche Prüfung seines QR-Codes bereit.</summary>
public sealed class MembershipCardService(
    WeVereinDbContext db, IDataProtectionProvider protection, TimeProvider time,
    ILogger<MembershipCardService> logger)
{
    private const string ProtectorPurpose = "WeVerein.MembershipCard.v1";
    private readonly IDataProtector protector = protection.CreateProtector(ProtectorPurpose);

    /// <summary>Liefert den Ausweis des mit dem Mitgliedskonto verknüpften Mitglieds ohne Finanz- oder Kontaktdaten.</summary>
    public async Task<MemberCardResponse?> GetOwnCardAsync(Guid memberAccountId, CancellationToken cancellationToken)
    {
        var account = await db.MemberAccounts.AsNoTracking()
            .SingleOrDefaultAsync(item => item.MemberAccountId == memberAccountId, cancellationToken);
        if (account is null) return null;
        var member = await db.Members.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == account.OrganizationId &&
                item.MemberId == account.MemberId && !item.IsDeleted, cancellationToken);
        if (member is null) return null;
        var organizationName = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken);
        var logo = await db.OrganizationLogos.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId)
            .Select(item => new { item.ContentType, item.ImageData })
            .SingleOrDefaultAsync(cancellationToken);
        var active = IsActive(member.Status);
        var validUntil = new DateOnly(time.GetUtcNow().Year, 12, 31);
        var verificationUrl = active
            ? "ausweis/" + WebEncoders.Base64UrlEncode(protector.Protect(EncodePayload(member.OrganizationId, member.MemberId)))
            : null;
        var logoDataUrl = logo is null ? null : $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.ImageData)}";
        return new MemberCardResponse(organizationName, DisplayName(member), member.MemberNumber, active,
            member.EntryDate, validUntil, verificationUrl, logoDataUrl);
    }

    /// <summary>Prüft einen Ausweis-Token und liefert den aktuellen Mitgliedsstatus; unbekannte Token liefern null.</summary>
    public async Task<MembershipCardVerificationResponse?> VerifyAsync(string token, CancellationToken cancellationToken)
    {
        if (!TryDecodeToken(token, out var organizationId, out var memberId)) return null;
        var member = await db.Members.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId &&
                item.MemberId == memberId && !item.IsDeleted, cancellationToken);
        if (member is null) return null;
        var organizationName = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == member.OrganizationId)
            .Select(item => item.Name).SingleOrDefaultAsync(cancellationToken);
        var validUntil = new DateOnly(time.GetUtcNow().Year, 12, 31);
        // Gelöschte Mitglieder liefern keine Ausweisdaten mehr, ausgetretene nur den Status Nicht gültig.
        var response = new MembershipCardVerificationResponse(organizationName, DisplayName(member),
            member.MemberNumber, IsActive(member.Status), validUntil);
        logger.LogInformation("Mitgliedsausweis geprüft: Mitglied {MemberId}, Ergebnis {Result}.",
            member.MemberId, response.Active ? "Gültig" : "Nicht gültig");
        return response;
    }

    /// <summary>Liefert Organisation und Mitglied aus einem gültigen Ausweis-Token, sonst false.</summary>
    public bool TryDecodeToken(string token, out Guid organizationId, out Guid memberId)
    {
        organizationId = Guid.Empty;
        memberId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(token) || token.Contains('/')) return false;
        try { return TryDecodePayload(protector.Unprotect(WebEncoders.Base64UrlDecode(token)), out organizationId, out memberId); }
        catch (Exception exception) when (exception is CryptographicException or FormatException or ArgumentException) { return false; }
    }

    /// <summary>Gilt eine Mitgliedschaft nur im Status Aktiv als gültig.</summary>
    private static bool IsActive(string status) => status == "Active";

    /// <summary>Ermittelt den Anzeigenamen aus Firmenname oder Vor- und Nachname.</summary>
    private static string? DisplayName(Domain.Member member)
    {
        if (!string.IsNullOrWhiteSpace(member.CompanyName)) return member.CompanyName.Trim();
        var parts = new[] { member.FirstName, member.LastName }
            .Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()).ToArray();
        return parts.Length == 0 ? null : string.Join(" ", parts);
    }

    /// <summary>Kodiert Organisation und Mitglied als 32-Byte-Folge für die spätere Entschlüsselung.</summary>
    private static byte[] EncodePayload(Guid organizationId, Guid memberId)
    {
        var bytes = new byte[32];
        organizationId.TryWriteBytes(bytes.AsSpan(0, 16));
        memberId.TryWriteBytes(bytes.AsSpan(16, 16));
        return bytes;
    }

    /// <summary>Liest Organisation und Mitglied aus der entschlüsselten Ausweiskennung.</summary>
    private static bool TryDecodePayload(byte[] payload, out Guid organizationId, out Guid memberId)
    {
        organizationId = Guid.Empty;
        memberId = Guid.Empty;
        if (payload.Length != 32) return false;
        organizationId = new Guid(payload.AsSpan(0, 16));
        memberId = new Guid(payload.AsSpan(16, 16));
        return organizationId != Guid.Empty && memberId != Guid.Empty;
    }
}
