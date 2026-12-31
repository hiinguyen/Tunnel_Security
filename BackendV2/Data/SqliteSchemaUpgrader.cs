using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BackendV2.Data;

/// <summary>
/// Bản cài máy đơn dùng SQLite với <c>EnsureCreated</c>, vốn không động tới CSDL đã có. Lớp này bổ sung những gì model mới có thêm:
/// bảng, chỉ mục, và cột (cột phải cho phép null hoặc có giá trị mặc định). Chỉ thêm, không bao giờ sửa hay xóa.
/// </summary>
public static partial class SqliteSchemaUpgrader
{
    public static async Task UpgradeAsync(DbContext db, ILogger logger, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var existing = await ReadNamesAsync(db, "SELECT name FROM sqlite_master WHERE type IN ('table', 'index')", ct);

        // Cột trước, vì chỉ mục mới có thể nằm trên cột mới.
        foreach (var table in db.Model.GetRelationalModel().Tables.Where(t => existing.Contains(t.Name)))
        {
            var columns = await ReadNamesAsync(db, $"SELECT name FROM pragma_table_info('{table.Name.Replace("'", "''")}')", ct);
            foreach (var column in table.Columns.Where(c => !columns.Contains(c.Name)))
            {
                await ExecuteAsync(db, AddColumnSql(table, column), ct);
                logger.LogInformation("[Sqlite] Added column {Table}.{Column}", table.Name, column.Name);
            }
        }

        foreach (var statement in db.Database.GenerateCreateScript().Split(";\n", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                     .SelectMany(s => s.Split(";\r\n", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))
        {
            var match = CreateStatement().Match(statement);
            if (match.Success && !existing.Contains(match.Groups["name"].Value))
            {
                await ExecuteAsync(db, statement, ct);
                logger.LogInformation("[Sqlite] Created {Name}", match.Groups["name"].Value);
            }
        }

        await transaction.CommitAsync(ct);
    }

    private static string AddColumnSql(ITable table, IColumn column)
    {
        var sql = $"ALTER TABLE \"{table.Name}\" ADD COLUMN \"{column.Name}\" {column.StoreType}";
        if (column.IsNullable)
        {
            return $"{sql} NULL";
        }

        if (!column.TryGetDefaultValue(out var value) || value is null or DBNull)
        {
            throw new InvalidOperationException($"New column {table.Name}.{column.Name} must be nullable or have a default value");
        }

        return $"{sql} NOT NULL DEFAULT {column.StoreTypeMapping.GenerateSqlLiteral(value)}";
    }

    private static async Task<HashSet<string>> ReadNamesAsync(DbContext db, string sql, CancellationToken ct)
    {
        await using var command = await CreateCommandAsync(db, sql, ct);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(ct))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static async Task ExecuteAsync(DbContext db, string sql, CancellationToken ct)
    {
        await using var command = await CreateCommandAsync(db, sql, ct);
        await command.ExecuteNonQueryAsync(ct);
    }

    // Dùng thẳng DbCommand: ExecuteSqlRaw coi dấu ngoặc nhọn trong script là tham số.
    private static async Task<DbCommand> CreateCommandAsync(DbContext db, string sql, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await db.Database.OpenConnectionAsync(ct);
        }

        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = (db.Database.CurrentTransaction as Microsoft.EntityFrameworkCore.Infrastructure.IInfrastructure<DbTransaction>)?.Instance;
        return command;
    }

    [GeneratedRegex("""^CREATE (?:TABLE|(?:UNIQUE )?INDEX) "(?<name>[^"]+)" """, RegexOptions.CultureInvariant)]
    private static partial Regex CreateStatement();
}
