using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WeVerein.Api.Contracts;
using WeVerein.Api.Data;
using WeVerein.Api.Services;
using Xunit.Abstractions;

namespace WeVerein.Api.Tests;

public sealed class TempReproTests(ITestOutputHelper output)
{
    [Fact]
    public async Task Repro()
    {
        var source = @"D:\git\WeVerein\data\WirHSV.db";
        var target = Path.Combine(Path.GetTempPath(), $"repro-{Guid.NewGuid():N}.db");
        File.Copy(source, target);
        if (File.Exists(source + "-wal")) File.Copy(source + "-wal", target + "-wal");
        if (File.Exists(source + "-shm")) File.Copy(source + "-shm", target + "-shm");
        await using var db = new WeVereinDbContext(new DbContextOptionsBuilder<WeVereinDbContext>()
            .EnableSensitiveDataLogging().LogTo(m => output.WriteLine(m))
            .UseSqlite($"Data Source={target};Pooling=False;Foreign Keys=True").Options);
        var conn = db.Database.GetDbConnection();
        await conn.OpenAsync();
        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT sql FROM sqlite_master WHERE sql IS NOT NULL AND (tbl_name='Resolutions' OR tbl_name='MeetingAgendaItems')";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync()) output.WriteLine("SCHEMA: " + reader.GetString(0));
        }
        var item = await db.MeetingAgendaItems.FirstOrDefaultAsync(i => i.Title == "1");
        output.WriteLine($"item={item?.AgendaItemId} meeting={item?.MeetingId} org={item?.OrganizationId}");
        Assert.NotNull(item);
        var items = await db.MeetingAgendaItems.Where(i => i.MeetingId == item!.MeetingId)
            .OrderBy(i => i.SortOrder).ToListAsync();
        foreach (var i in items) output.WriteLine($"before {i.SortOrder} {i.Title} minutes={i.Minutes}");
        var resolutions = await db.Resolutions.Where(r => r.MeetingId == item!.MeetingId).ToListAsync();
        foreach (var r in resolutions) output.WriteLine($"res {r.AgendaItemId} {r.Text}");
        var entries = items.Skip(1).Select(i => new MeetingAgendaEntryRequest { AgendaItemId = i.AgendaItemId, Title = i.Title }).ToList();
        try
        {
            var service = new MeetingService(db);
            var result = await service.UpdateAgendaAsync(item!.OrganizationId, Guid.NewGuid(), item.MeetingId, entries, CancellationToken.None);
            output.WriteLine($"result={result?.AgendaItems?.Count}");
        }
        catch (Exception ex)
        {
            output.WriteLine(ex.ToString());
            throw;
        }
    }
}
