using WeVerein.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace WeVerein.Api.Services;

/// <summary>Bestimmt das aktuelle Datum in der Zeitzone einer Organisation für fachliche Tagesgrenzen.</summary>
internal static class OrganizationClock
{
    /// <summary>Liest die Zeitzone der Organisation und liefert das dort gültige Tagesdatum.</summary>
    public static async Task<DateOnly> GetLocalTodayAsync(
        WeVereinDbContext db, Guid organizationId, CancellationToken cancellationToken)
    {
        var timeZoneId = await db.Organizations.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId)
            .Select(item => item.TimeZone)
            .SingleOrDefaultAsync(cancellationToken) ?? "UTC";
        var timeZone = ResolveTimeZone(timeZoneId);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
    }

    /// <summary>Löst eine Zeitzonenkennung auf und verwendet bei ungültigen Angaben UTC.</summary>
    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
