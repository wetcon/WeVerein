using System.Security.Claims;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Domain;
using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Controllers;

/// <summary>Verwaltet die organisationsgebundenen Jubiläumsstufen des Jubilarenfilters der Mitgliederliste.</summary>
[ApiController]
[Authorize(Policy = "MembersRead")]
[Route("api/organization/anniversary-stages")]
public sealed class AnniversaryStagesController(WeVereinDbContext dbContext) : ControllerBase
{
    /// <summary>Liefert die Jubiläumsstufen der eigenen Organisation mit den abgeleiteten Stufenlisten.</summary>
    [HttpGet]
    public async Task<ActionResult<AnniversaryStagesResponse>> Get(CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var stages = await AnniversaryFilter.ReadAsync(dbContext, organizationId, cancellationToken);
        return Ok(ToResponse(stages));
    }

    /// <summary>Speichert die Jubiläumsstufen nach Prüfung der Mindestwerte und Schalter.</summary>
    [HttpPut]
    [Authorize(Policy = "MembersWrite")]
    public async Task<ActionResult<AnniversaryStagesResponse>> Update(
        AnniversaryStagesRequest request, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out var actorId)) return Forbid();
        if (request.AgeMinimum is < AnniversaryFilter.MinStage or > AnniversaryFilter.MaxAgeStage)
            ModelState.AddModelError(nameof(request.AgeMinimum), "Das Mindestalter liegt außerhalb des zulässigen Bereichs.");
        if (request.MembershipYearMinimum is < AnniversaryFilter.MinStage or > AnniversaryFilter.MaxMembershipStage)
            ModelState.AddModelError(nameof(request.MembershipYearMinimum), "Die Mindestmitgliedsjahre liegen außerhalb des zulässigen Bereichs.");
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        await using var transaction = await OrganizationWriteLock.BeginAsync(dbContext, organizationId, cancellationToken);
        var stages = await dbContext.AnniversaryStages
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId, cancellationToken);
        if (stages is null)
        {
            var created = new AnniversaryStages { AnniversaryStagesId = Guid.NewGuid(), OrganizationId = organizationId };
            dbContext.AnniversaryStages.Add(created);
            stages = created;
        }
        stages.AgeMinimum = request.AgeMinimum ?? stages.AgeMinimum;
        stages.AgeEnabled = request.AgeEnabled ?? stages.AgeEnabled;
        stages.MembershipYearMinimum = request.MembershipYearMinimum ?? stages.MembershipYearMinimum;
        stages.MembershipYearsEnabled = request.MembershipYearsEnabled ?? stages.MembershipYearsEnabled;
        dbContext.AuditEntries.Add(new AuditEntry
        {
            AuditEntryId = Guid.NewGuid(),
            OrganizationId = organizationId,
            AdministratorId = actorId,
            Action = "AnniversaryStagesUpdated",
            EntityType = "AnniversaryStages",
            EntityId = stages.AnniversaryStagesId,
            OccurredAt = DateTimeOffset.UtcNow,
            ChangeSummary = "Jubiläumsstufen geändert."
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return Ok(ToResponse(stages!));
    }

    /// <summary>Bildet die Antwort aus den Stufen und den daraus abgeleiteten Stufenlisten.</summary>
    private static AnniversaryStagesResponse ToResponse(AnniversaryStages stages) => new(
        stages.AgeMinimum,
        stages.AgeEnabled,
        AnniversaryFilter.DeriveStages(stages.AgeMinimum, AnniversaryFilter.MaxAgeStage),
        stages.MembershipYearMinimum,
        stages.MembershipYearsEnabled,
        AnniversaryFilter.DeriveStages(stages.MembershipYearMinimum, AnniversaryFilter.MaxMembershipStage));
}
