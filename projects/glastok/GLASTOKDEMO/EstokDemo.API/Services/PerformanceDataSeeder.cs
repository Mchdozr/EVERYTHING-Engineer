using System.Data.Common;
using System.Globalization;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.API.Services;

public sealed record PerformanceDataSeedOptions(
    int ProductCount = 10_000,
    int MovementCount = 1_000_000,
    int NotificationCount = 100_000,
    int BatchSize = 5_000)
{
    public static bool ShouldRun(string? environmentName, string? explicitOptIn) =>
        string.Equals(environmentName, "Performance", StringComparison.OrdinalIgnoreCase)
        && string.Equals(explicitOptIn, "true", StringComparison.OrdinalIgnoreCase);

    public static PerformanceDataSeedOptions FromEnvironment(Func<string, string?> getValue)
    {
        return new PerformanceDataSeedOptions(
            ReadPositiveInt(getValue, "PERFORMANCE_PRODUCT_COUNT", 10_000),
            ReadPositiveInt(getValue, "PERFORMANCE_MOVEMENT_COUNT", 1_000_000),
            ReadPositiveInt(getValue, "PERFORMANCE_NOTIFICATION_COUNT", 100_000),
            ReadPositiveInt(getValue, "PERFORMANCE_SEED_BATCH_SIZE", 5_000));
    }

    private static int ReadPositiveInt(Func<string, string?> getValue, string name, int fallback)
    {
        var raw = getValue(name);
        return int.TryParse(raw, out var value) && value > 0 ? value : fallback;
    }
}

public interface IPerformanceDataSeeder
{
    Task SeedAsync(PerformanceDataSeedOptions options, CancellationToken cancellationToken = default);
}

public interface IPerformanceDataStore
{
    Task<IAsyncDisposable> AcquireSeedLockAsync(CancellationToken cancellationToken);
    Task EnsurePrerequisitesAsync(CancellationToken cancellationToken);
    Task UpsertProductsAsync(int start, int count, CancellationToken cancellationToken);
    Task UpsertStockLevelsAsync(CancellationToken cancellationToken);
    Task<int> GetMovementCountAsync(CancellationToken cancellationToken);
    Task InsertMovementsAsync(int start, int count, CancellationToken cancellationToken);
    Task<int> GetNotificationCountAsync(CancellationToken cancellationToken);
    Task InsertNotificationsAsync(int start, int count, CancellationToken cancellationToken);
    void ClearTracker();
}

public sealed class PerformanceDataSeeder : IPerformanceDataSeeder
{
    private readonly IPerformanceDataStore _store;
    private readonly ILogger<PerformanceDataSeeder> _logger;

    public PerformanceDataSeeder(
        IPerformanceDataStore store,
        ILogger<PerformanceDataSeeder> logger)
    {
        _store = store;
        _logger = logger;
    }

    public async Task SeedAsync(
        PerformanceDataSeedOptions options,
        CancellationToken cancellationToken = default)
    {
        await using var seedLock = await _store.AcquireSeedLockAsync(cancellationToken);

        _logger.LogWarning(
            "Performance fixture başlatılıyor: {Products} ürün, {Movements} hareket, {Notifications} bildirim.",
            options.ProductCount,
            options.MovementCount,
            options.NotificationCount);

        await _store.EnsurePrerequisitesAsync(cancellationToken);
        for (var start = 1; start <= options.ProductCount; start += options.BatchSize)
        {
            var count = Math.Min(options.BatchSize, options.ProductCount - start + 1);
            await _store.UpsertProductsAsync(start, count, cancellationToken);
            _store.ClearTracker();
        }

        await _store.UpsertStockLevelsAsync(cancellationToken);

        var movementCount = await _store.GetMovementCountAsync(cancellationToken);
        while (movementCount < options.MovementCount)
        {
            var count = Math.Min(options.BatchSize, options.MovementCount - movementCount);
            await _store.InsertMovementsAsync(movementCount + 1, count, cancellationToken);
            movementCount += count;
            _store.ClearTracker();
        }

        var notificationCount = await _store.GetNotificationCountAsync(cancellationToken);
        while (notificationCount < options.NotificationCount)
        {
            var count = Math.Min(options.BatchSize, options.NotificationCount - notificationCount);
            await _store.InsertNotificationsAsync(notificationCount + 1, count, cancellationToken);
            notificationCount += count;
            _store.ClearTracker();
        }

        _store.ClearTracker();
        _logger.LogInformation("Performance fixture hedefleri hazır.");
    }
}

public sealed class SqlServerPerformanceDataStore : IPerformanceDataStore
{
    private const string SeedLockResource = "EstokDemo.PerformanceDataSeeder";
    private readonly ApplicationDbContext _context;
    private readonly ILogger<SqlServerPerformanceDataStore> _logger;

    public SqlServerPerformanceDataStore(
        ApplicationDbContext context,
        ILogger<SqlServerPerformanceDataStore> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<IAsyncDisposable> AcquireSeedLockAsync(CancellationToken cancellationToken)
    {
        await _context.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var command = _context.Database.GetDbConnection().CreateCommand();
            command.CommandText =
                """
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock
                    @Resource = @resource,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Session',
                    @LockTimeout = 120000;
                SELECT @result;
                """;
            AddParameter(command, "@resource", SeedLockResource);

            var scalarResult = await command.ExecuteScalarAsync(cancellationToken);
            if (scalarResult is null or DBNull)
                throw new InvalidOperationException("Performance seed lock sonucu SQL Server'dan dönmedi.");

            var result = Convert.ToInt32(scalarResult, CultureInfo.InvariantCulture);
            if (result < 0)
                throw new InvalidOperationException($"Performance seed lock alınamadı. SQL sonucu: {result}.");

            return new SqlServerSeedLockLease(_context, _logger);
        }
        catch
        {
            try
            {
                await _context.Database.CloseConnectionAsync();
            }
            catch (Exception closeException)
            {
                _logger.LogWarning(closeException, "Başarısız lock alımı sonrası SQL session kapatılamadı.");
            }
            throw;
        }
    }

    public Task EnsurePrerequisitesAsync(CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlRawAsync(
            """
            IF NOT EXISTS (SELECT 1 FROM [Categories] WHERE [Name] = N'Performance Fixture')
                INSERT INTO [Categories] ([Name], [Description], [IsActive], [CreatedAt])
                VALUES (N'Performance Fixture', N'Yalnız performans ortamı verileri', 1, SYSUTCDATETIME());

            IF NOT EXISTS (SELECT 1 FROM [Warehouses] WHERE [Code] = N'PERF-WH')
                INSERT INTO [Warehouses] ([Code], [Name], [Address], [IsActive], [CreatedAt])
                VALUES (N'PERF-WH', N'Performance Deposu', N'İzole performans fixture deposu', 1, SYSUTCDATETIME());
            """,
            cancellationToken);

    public Task UpsertProductsAsync(
        int start,
        int count,
        CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DECLARE @CategoryId int =
                (SELECT TOP (1) [Id] FROM [Categories] WHERE [Name] = N'Performance Fixture');

            WITH Numbers AS
            (
                SELECT TOP ({count})
                    ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) + {start - 1} AS [N]
                FROM sys.all_objects a CROSS JOIN sys.all_objects b
            )
            INSERT INTO [Products]
                ([Code], [Name], [Description], [Barcode], [CategoryId], [UnitPrice],
                 [StockQuantity], [MinStockLevel], [IsActive], [CreatedAt], [UpdatedAt])
            SELECT
                CONCAT(N'PERF-', FORMAT([N], 'D8')),
                CONCAT(N'Performance Ürünü ', [N]),
                N'İzole performans fixture kaydı',
                CONCAT(N'99', FORMAT([N], 'D11')),
                @CategoryId,
                CAST(10 + ([N] % 10000) AS decimal(18,2)),
                100,
                10,
                1,
                DATEADD(minute, -([N] % 525600), SYSUTCDATETIME()),
                NULL
            FROM Numbers n
            WHERE NOT EXISTS
                (SELECT 1 FROM [Products] p WHERE p.[Code] = CONCAT(N'PERF-', FORMAT(n.[N], 'D8')));
            """,
            cancellationToken);

    public Task UpsertStockLevelsAsync(CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlRawAsync(
            """
            DECLARE @WarehouseId int =
                (SELECT TOP (1) [Id] FROM [Warehouses] WHERE [Code] = N'PERF-WH');

            INSERT INTO [StockLevels]
                ([ProductId], [WarehouseId], [Quantity], [ReservedQuantity], [LastUpdated])
            SELECT p.[Id], @WarehouseId, 100, p.[Id] % 8, SYSUTCDATETIME()
            FROM [Products] p
            WHERE p.[Code] LIKE N'PERF-%'
              AND NOT EXISTS
                  (SELECT 1 FROM [StockLevels] s
                   WHERE s.[ProductId] = p.[Id] AND s.[WarehouseId] = @WarehouseId);
            """,
            cancellationToken);

    public Task<int> GetMovementCountAsync(CancellationToken cancellationToken) =>
        _context.StockMovements
            .AsNoTracking()
            .CountAsync(x => x.Notes == "PERF-FIXTURE", cancellationToken);

    public Task InsertMovementsAsync(
        int start,
        int count,
        CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DECLARE @WarehouseId int =
                (SELECT TOP (1) [Id] FROM [Warehouses] WHERE [Code] = N'PERF-WH');
            DECLARE @UserId int =
                (SELECT TOP (1) [Id] FROM [Users] WHERE [Username] = N'admin');

            WITH Products AS
            (
                SELECT [Id], ROW_NUMBER() OVER (ORDER BY [Id]) AS [RN],
                       COUNT(*) OVER () AS [Total]
                FROM [Products]
                WHERE [Code] LIKE N'PERF-%'
            ),
            Numbers AS
            (
                SELECT TOP ({count})
                    ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) + {start - 1} AS [N]
                FROM sys.all_objects a CROSS JOIN sys.all_objects b
            )
            INSERT INTO [StockMovements]
                ([ProductId], [WarehouseId], [DestinationWarehouseId], [MovementType],
                 [Quantity], [Date], [UserId], [CreatedByUsername], [IpAddress], [Notes], [CreatedAt])
            SELECT p.[Id], @WarehouseId, NULL, CASE WHEN n.[N] % 4 = 0 THEN 6 ELSE 1 END,
                   1 + (n.[N] % 25), DATEADD(second, -(n.[N] % 31536000), SYSUTCDATETIME()),
                   @UserId, N'admin', N'127.0.0.1', N'PERF-FIXTURE',
                   DATEADD(second, -(n.[N] % 31536000), SYSUTCDATETIME())
            FROM Numbers n
            JOIN Products p ON p.[RN] = ((n.[N] - 1) % p.[Total]) + 1;
            """,
            cancellationToken);

    public Task<int> GetNotificationCountAsync(CancellationToken cancellationToken) =>
        _context.Notifications
            .AsNoTracking()
            .CountAsync(x => x.Title.StartsWith("PERF-FIXTURE"), cancellationToken);

    public Task InsertNotificationsAsync(
        int start,
        int count,
        CancellationToken cancellationToken) =>
        _context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            DECLARE @UserId int =
                (SELECT TOP (1) [Id] FROM [Users] WHERE [Username] = N'admin');

            WITH Numbers AS
            (
                SELECT TOP ({count})
                    ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) + {start - 1} AS [N]
                FROM sys.all_objects a CROSS JOIN sys.all_objects b
            )
            INSERT INTO [Notifications]
                ([UserId], [Type], [Title], [Message], [IsRead], [CreatedAt],
                 [ReadAt], [EntityType], [EntityId], [NavigationUrl])
            SELECT @UserId, 6, CONCAT(N'PERF-FIXTURE ', [N]),
                   CONCAT(N'Performance bildirimi ', [N]), CASE WHEN [N] % 5 = 0 THEN 1 ELSE 0 END,
                   DATEADD(second, -([N] % 7776000), SYSUTCDATETIME()),
                   CASE WHEN [N] % 5 = 0 THEN SYSUTCDATETIME() ELSE NULL END,
                   N'Product', NULL, N'/products'
            FROM Numbers;
            """,
            cancellationToken);

    public void ClearTracker() => _context.ChangeTracker.Clear();

    private static void AddParameter(
        DbCommand command,
        string name,
        object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private sealed class SqlServerSeedLockLease : IAsyncDisposable
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger _logger;
        private int _disposed;

        public SqlServerSeedLockLease(
            ApplicationDbContext context,
            ILogger logger)
        {
            _context = context;
            _logger = logger;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            try
            {
                await using var command = _context.Database.GetDbConnection().CreateCommand();
                command.CommandText =
                    """
                    EXEC sys.sp_releaseapplock
                        @Resource = @resource,
                        @LockOwner = 'Session';
                    """;
                AddParameter(command, "@resource", SeedLockResource);
                await command.ExecuteNonQueryAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Performance seed lock açıkça bırakılamadı; SQL session kapatılıyor.");
            }
            finally
            {
                try
                {
                    await _context.Database.CloseConnectionAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Performance seed SQL session kapatılamadı.");
                }
            }
        }
    }
}
