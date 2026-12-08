using System.Runtime.CompilerServices;
using System.Text.Json;
using EstokDemo.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.Auditing;

/// <summary>
/// GÜV-09: iş kayıtlarındaki değişiklikleri merkezi olarak denetim kaydına (AuditLogs) yazar.
/// Sipariş, fatura, stok hareketi, müşteri ve firma profili için ekleme/değişiklik/silme; ürün için
/// ekleme ve katalog alanı (fiyat, ad, kod...) değişiklikleri — silme (pasifleştirme) nedeniyle birlikte
/// controller'da yazılıyor, stok miktarı değişimi stok hareketinde görülüyor.
/// Değişiklikler kaydedildikten sonra aynı bağlam (ve varsa aynı transaction) içinde yazılır;
/// denetim yazımı başarısız olursa iş işlemi bozulmaz, hata loglanır.
/// </summary>
public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    private static readonly HashSet<string> IgnoredProperties = new(StringComparer.Ordinal)
    {
        "RowVersion", "CatalogVersion", "UpdatedAt", "LastUpdated", "CreatedAt",
        // FON-13: faturadaki satıcı/alıcı kopyası (kişisel veri); kesim, Status değişikliğiyle kayıtta.
        "SellerSnapshotJson", "BuyerSnapshotJson"
    };

    // Ürün: yalnızca bu alanlar değişince denetim kaydı (StockQuantity hareketlerle izleniyor).
    private static readonly HashSet<string> ProductCatalogProperties = new(StringComparer.Ordinal)
    {
        "Code", "Name", "Description", "Barcode", "CategoryId", "UnitPriceAmount", "MinStockLevel", "IsActive"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IAuditActor _actor;
    private readonly ILogger<AuditSaveChangesInterceptor> _logger;
    private readonly ConditionalWeakTable<DbContext, List<PendingAudit>> _pending = new();

    public AuditSaveChangesInterceptor(IAuditActor actor, ILogger<AuditSaveChangesInterceptor> logger)
    {
        _actor = actor;
        _logger = logger;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (TakeLogs(eventData.Context) is { } logs)
        {
            try
            {
                eventData.Context!.Set<AuditLog>().AddRange(logs);
                eventData.Context.SaveChanges();
            }
            catch (Exception ex)
            {
                Abandon(eventData.Context!, logs, ex);
            }
        }

        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (TakeLogs(eventData.Context) is { } logs)
        {
            try
            {
                eventData.Context!.Set<AuditLog>().AddRange(logs);
                await eventData.Context.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Abandon(eventData.Context!, logs, ex);
            }
        }

        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Discard(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return Task.CompletedTask;
    }

    private void Capture(DbContext? context)
    {
        if (context is null)
            return;

        var pending = new List<PendingAudit>();
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && Describe(entry) is { } audit)
            {
                pending.Add(audit);
            }
        }

        _pending.AddOrUpdate(context, pending);
    }

    private List<AuditLog>? TakeLogs(DbContext? context)
    {
        if (context is null || !_pending.TryGetValue(context, out var pending))
            return null;

        _pending.Remove(context);
        if (pending.Count == 0)
            return null;

        var actor = _actor.Current;
        var now = DateTime.UtcNow;
        return pending.Select(audit => new AuditLog
            {
                ActionType = audit.Action,
                EntityType = audit.EntityType,
                // Eklenen kaydın Id'si kaydedildikten sonra bellidir.
                EntityId = audit.Entry.State == EntityState.Detached ? audit.EntityId : KeyOf(audit.Entry),
                EntityDescription = Truncate(audit.Description(), 500),
                Details = audit.Details,
                Username = actor.Username,
                UserId = actor.UserId,
                IpAddress = actor.IpAddress,
                Timestamp = now
            })
            .ToList();
    }

    private void Discard(DbContext? context)
    {
        if (context is not null)
            _pending.Remove(context);
    }

    private void Abandon(DbContext context, List<AuditLog> logs, Exception ex)
    {
        foreach (var log in logs)
            context.Entry(log).State = EntityState.Detached;
        _logger.LogError(ex, "Denetim kaydı yazılamadı ({Count} kayıt)", logs.Count);
    }

    private static PendingAudit? Describe(EntityEntry entry)
    {
        var action = entry.State switch
        {
            EntityState.Added => AuditActionType.Create,
            EntityState.Deleted => AuditActionType.Delete,
            _ => AuditActionType.Update
        };

        switch (entry.Entity)
        {
            case SalesOrder order:
                return Pending(entry, action, nameof(SalesOrder), () => order.OrderNumber,
                    Summary(entry, "Status", "CustomerId", "WarehouseId", "GrandTotal"));
            case Invoice invoice:
                return Pending(entry, action, nameof(Invoice), () => invoice.InvoiceNumber,
                    Summary(entry, "Type", "Status", "CustomerId", "SalesOrderId", "WarehouseId", "GrandTotal"));
            case StockMovement movement:
                return Pending(entry, action, nameof(StockMovement),
                    () => $"{movement.MovementType} {movement.Quantity} (Ürün #{movement.ProductId}, Depo #{movement.WarehouseId})",
                    Summary(entry, "MovementType", "ProductId", "WarehouseId", "DestinationWarehouseId", "Quantity", "QuantityDelta"));
            case CompanyProfile profile:
                return Pending(entry, action, nameof(CompanyProfile), () => profile.CompanyTitle,
                    Summary(entry, "CompanyTitle", "TaxNumber"));
            case BusinessSettings:
                // ÜRN-04: KDV seti, belge önekleri, para birimi, saat dilimi değişiklikleri.
                return Pending(entry, action, nameof(BusinessSettings), () => "İşletme ayarları",
                    Summary(entry, "InvoicePrefix", "OrderPrefix", "NumberIncludesYear", "NumberDigits", "VatRates",
                        "DefaultVatRate", "CurrencyCode", "CurrencySymbol", "UtcOffsetMinutes"));
            case UnitOfMeasure unit:
                return Pending(entry, action, "Unit", () => $"{unit.Code} {unit.Name}",
                    Summary(entry, "Code", "Name", "Symbol", "DecimalPlaces", "IsActive"));
            case Customer customer:
                // KVKK: kişisel veri değerleri denetim kaydına kopyalanmaz; yalnızca değişen alan adları.
                return Pending(entry, action, nameof(Customer), () => customer.DisplayName,
                    Summary(entry, "Type", "IsActive"), valuesInChanges: false);
            case Product product when action == AuditActionType.Create:
                return new PendingAudit(entry, action, nameof(Product), null,
                    () => $"{product.Code.Value} {product.Name}",
                    Summary(entry, "Code", "Name", "CategoryId", "UnitPriceAmount"));
            case Product product when action == AuditActionType.Update:
                var changes = Changes(entry, ProductCatalogProperties.Contains, valuesInChanges: true);
                return changes is null
                    ? null
                    : new PendingAudit(entry, action, nameof(Product), KeyOf(entry),
                        () => $"{product.Code.Value} {product.Name}", changes);
            default:
                return null;
        }
    }

    private static PendingAudit? Pending(
        EntityEntry entry,
        AuditActionType action,
        string entityType,
        Func<string?> description,
        string summary,
        bool valuesInChanges = true)
    {
        string? details = summary;
        if (action == AuditActionType.Update)
        {
            details = Changes(entry, property => !IgnoredProperties.Contains(property), valuesInChanges);
            if (details is null)
                return null;
        }

        return new PendingAudit(entry, action, entityType, KeyOf(entry), description, details);
    }

    private static string Summary(EntityEntry entry, params string[] properties) =>
        JsonSerializer.Serialize(
            properties
                .Select(name => entry.Metadata.FindProperty(name) is null ? null : entry.Property(name))
                .Where(property => property is not null)
                .ToDictionary(property => property!.Metadata.Name, property => Format(property!.CurrentValue)),
            JsonOptions);

    private static string? Changes(EntityEntry entry, Func<string, bool> include, bool valuesInChanges)
    {
        var changed = entry.Properties
            .Where(property => property.IsModified
                && include(property.Metadata.Name)
                && !Equals(property.OriginalValue, property.CurrentValue))
            .ToList();
        if (changed.Count == 0)
            return null;

        return valuesInChanges
            ? JsonSerializer.Serialize(
                changed.ToDictionary(
                    property => property.Metadata.Name,
                    property => new[] { Format(property.OriginalValue), Format(property.CurrentValue) }),
                JsonOptions)
            : JsonSerializer.Serialize(new { Changed = changed.Select(property => property.Metadata.Name) }, JsonOptions);
    }

    private static string? Format(object? value) => value switch
    {
        null => null,
        DateTime date => date.ToString("O"),
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.ToString()
    };

    private static int? KeyOf(EntityEntry entry) =>
        entry.Metadata.FindProperty("Id") is not null && entry.Property("Id").CurrentValue is int id && id > 0
            ? id
            : null;

    private static string? Truncate(string? value, int length) =>
        value is null || value.Length <= length ? value : value[..length];

    private sealed record PendingAudit(
        EntityEntry Entry,
        AuditActionType Action,
        string EntityType,
        int? EntityId,
        Func<string?> Description,
        string? Details);
}
