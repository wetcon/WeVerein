using WeVerein.Api.Contracts;
using WeVerein.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Erweitert die Administrationsdienste um die organisationsgebundene Logo-Pflege.</summary>
public sealed partial class AdministrationService
{
    /// <summary>Liest das Vereinslogo einer Organisation ohne Tracking der Bilddaten.</summary>
    public async Task<OrganizationLogoContent?> GetOrganizationLogoAsync(
        Guid organizationId, CancellationToken cancellationToken)
    {
        return await db.OrganizationLogos.AsNoTracking()
            .Where(logo => logo.OrganizationId == organizationId)
            .Select(logo => new OrganizationLogoContent(logo.ContentType, logo.ImageData))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Fügt ein Logo hinzu oder ersetzt das bestehende und protokolliert die Änderung.</summary>
    public async Task<bool> SaveOrganizationLogoAsync(
        Guid organizationId,
        Guid actorId,
        string contentType,
        byte[] imageData,
        CancellationToken cancellationToken)
    {
        if (!await db.Organizations.AnyAsync(
                organization => organization.OrganizationId == organizationId, cancellationToken))
        {
            return false;
        }

        var logo = await db.OrganizationLogos.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId, cancellationToken);
        if (logo is null)
        {
            logo = new OrganizationLogo { OrganizationId = organizationId, ContentType = contentType, ImageData = imageData };
            db.OrganizationLogos.Add(logo);
        }
        else
        {
            logo.ContentType = contentType;
            logo.ImageData = imageData;
        }

        AddAudit(organizationId, actorId, "OrganizationLogo", organizationId, "OrganizationLogoUpdated");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Entfernt ein Vereinslogo und protokolliert die erfolgreiche Entfernung.</summary>
    public async Task<bool> RemoveOrganizationLogoAsync(
        Guid organizationId,
        Guid actorId,
        CancellationToken cancellationToken)
    {
        var logo = await db.OrganizationLogos.SingleOrDefaultAsync(
            item => item.OrganizationId == organizationId, cancellationToken);
        if (logo is null)
        {
            return false;
        }

        db.OrganizationLogos.Remove(logo);
        AddAudit(organizationId, actorId, "OrganizationLogo", organizationId, "OrganizationLogoRemoved");
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
