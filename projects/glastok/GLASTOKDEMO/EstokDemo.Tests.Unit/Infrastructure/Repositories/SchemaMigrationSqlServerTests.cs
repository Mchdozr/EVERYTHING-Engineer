using EstokDemo.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// Temiz veritabanına yalnızca migration'lar uygulandığında modeldeki her tablo/kolon oluşmalı.
/// Bazı kolonlar yıllarca yalnızca açılıştaki ham SQL (Program.cs EnsureSchemaUpdatesAsync) ile
/// ekleniyordu; migration'larla kurulan veritabanında eksik kalıyordu. <c>ESTOK_TEST_SQLSERVER</c>
/// verilirse çalışır; yoksa atlanır.
/// </summary>
public sealed class SchemaMigrationSqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task FreshMigrations_CreateEveryModelColumn()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokSchemaTest_{Guid.NewGuid():N}"[..40]
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        try
        {
            await using var context = new ApplicationDbContext(options);
            await context.Database.MigrateAsync();

            var columns = (await context.Database
                    .SqlQueryRaw<DatabaseColumn>(
                        """
                        SELECT t.name AS TableName, c.name AS ColumnName
                        FROM sys.columns c
                        INNER JOIN sys.tables t ON t.object_id = c.object_id
                        """)
                    .ToListAsync())
                .Select(column => (column.TableName, column.ColumnName))
                .ToHashSet();

            var missing = new List<string>();
            foreach (var entityType in context.Model.GetEntityTypes())
            {
                var table = entityType.GetTableName();
                if (table is null)
                    continue;

                var storeObject = StoreObjectIdentifier.Table(table, entityType.GetSchema());
                foreach (var property in entityType.GetProperties())
                {
                    var column = property.GetColumnName(storeObject);
                    if (column is not null && !columns.Contains((table, column)))
                        missing.Add($"{table}.{column}");
                }
            }

            Assert.Empty(missing);
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    private sealed class DatabaseColumn
    {
        public string TableName { get; set; } = string.Empty;
        public string ColumnName { get; set; } = string.Empty;
    }
}
