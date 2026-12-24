using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace WeVerein.Api.Data;

/// <summary>Serialisiert zusammenhängende Schreibprüfungen innerhalb einer Organisation.</summary>
public static class OrganizationWriteLock
{
    /// <summary>Beginnt eine SQLite-Schreibtransaktion und sperrt den Organisationsdatensatz.</summary>
    public static async Task<IDbContextTransaction?> BeginAsync(WeVereinDbContext db, Guid organizationId, CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational()) return null;
        if (!db.Database.IsSqlite()) throw new InvalidOperationException("Die Schreibsperre erfordert SQLite.");
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE \"Organizations\" SET \"OrganizationId\" = \"OrganizationId\" WHERE \"OrganizationId\" = {organizationId}", cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
