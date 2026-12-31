using BackendV2.Data;
using BackendV2.Models;
using BackendV2.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BackendV2.Tests.Storage;

public sealed class SqliteSchemaUpgraderTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_folder.Sqlite("app.db")).Options);

    [Fact]
    public async Task Database_of_an_older_version_gains_the_new_tables_and_columns_and_keeps_its_data()
    {
        await using (var old = Open())
        {
            await old.Database.EnsureCreatedAsync();
            old.Nodes.Add(new Node { Id = "node-a", Name = "A" });
            old.Alerts.Add(new Alert { Key = "k", Rule = "r", Message = "m" });
            await old.SaveChangesAsync();
            await old.Database.ExecuteSqlRawAsync("""
                DROP TABLE "Commands"; DROP TABLE "NodeRegistrations"; DROP TABLE "LineRegistries";
                ALTER TABLE "Nodes" DROP COLUMN "DeletedAt"; ALTER TABLE "Nodes" DROP COLUMN "DeletedBy";
                ALTER TABLE "Alerts" DROP COLUMN "Occurrences";
                """);
        }

        await using (var db = Open())
        {
            await SqliteSchemaUpgrader.UpgradeAsync(db, NullLogger.Instance);
        }

        await using var upgraded = Open();
        Assert.Equal("A", (await upgraded.Nodes.SingleAsync()).Name);
        Assert.Equal(1, (await upgraded.Alerts.SingleAsync()).Occurrences);
        upgraded.Lines.Add(new Line { Id = 1, Name = "L", GatewayHardwareId = "hw" });
        upgraded.NodeRegistrations.Add(new NodeRegistration { LineId = 1, PiUid = "PI-1" });
        upgraded.LineRegistries.Add(new LineRegistry { LineId = 1 });
        upgraded.Commands.Add(new CommandRecord { Id = Guid.NewGuid() });
        await upgraded.SaveChangesAsync();

        // Chỉ mục duy nhất cũng phải được tạo, không chỉ bảng.
        upgraded.NodeRegistrations.Add(new NodeRegistration { LineId = 1, PiUid = "PI-1" });
        await Assert.ThrowsAsync<DbUpdateException>(() => upgraded.SaveChangesAsync());
    }

    [Fact]
    public async Task Upgrading_an_up_to_date_database_changes_nothing()
    {
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
        var log = new CapturingLogger<SqliteSchemaUpgraderTests>();

        await SqliteSchemaUpgrader.UpgradeAsync(db, log);

        Assert.Empty(log.Entries);
    }
}
