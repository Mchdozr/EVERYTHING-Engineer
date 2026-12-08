using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure;

public sealed class ReadIndexModelTests
{
    [Fact]
    public void ReadIndexes_AreUniqueAndMatchQueryShapes()
    {
        using var context = CreateContext();
        var indexes = context.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetIndexes())
            .ToList();

        var duplicateNames = indexes
            .Where(index => index.GetDatabaseName() != null)
            .GroupBy(index => index.GetDatabaseName(), StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();

        Assert.Empty(duplicateNames);
        AssertIndex<Notification>(context, "IX_Notifications_UserId_CreatedAt", "UserId", "CreatedAt");
        AssertIndex<StockMovement>(context, "IX_StockMovements_MovementType_Date", "MovementType", "Date");
        AssertIndex<EInvoiceOutbox>(
            context,
            "IX_EInvoiceOutbox_Status_NextRetryAt_CreatedAt",
            "Status",
            "NextRetryAt",
            "CreatedAt");
        AssertIndex<Invoice>(context, "IX_Invoices_Status_CreatedAt", "Status", "CreatedAt");
        AssertIndex<SalesOrder>(context, "IX_SalesOrders_Status_CreatedAt", "Status", "CreatedAt");
        AssertIndex<Customer>(context, "IX_Customers_IsActive_CreatedAt", "IsActive", "CreatedAt");
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=IndexModelOnly;Trusted_Connection=True")
            .Options;
        return new ApplicationDbContext(options);
    }

    private static void AssertIndex<TEntity>(
        ApplicationDbContext context,
        string databaseName,
        params string[] propertyNames)
    {
        var index = Assert.Single(context.Model.FindEntityType(typeof(TEntity))!
            .GetIndexes(),
            candidate => candidate.GetDatabaseName() == databaseName);
        Assert.Equal(propertyNames, index.Properties.Select(property => property.Name));
    }
}
