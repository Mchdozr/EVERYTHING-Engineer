using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

public sealed class DetailGraphTrackingTests
{
    [Fact]
    public async Task InvoiceDetail_ReadIsUntracked_WriteGraphRemainsTracked()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var context = new ApplicationDbContext(options);

        var category = new Category { Id = 1, Name = "Kategori" };
        var warehouse1 = new Warehouse { Id = 1, Name = "Depo 1", Code = "D1" };
        var warehouse2 = new Warehouse { Id = 2, Name = "Depo 2", Code = "D2" };
        var customer = new Customer { Id = 1, Name = "Müşteri" };
        var user = new User
        {
            Id = 1,
            Username = "user",
            Email = "user@example.test",
            PasswordHash = "hash"
        };
        var product = new Product
        {
            Id = 1,
            Code = ProductCode.Create("P-1"),
            Name = "Ürün",
            CategoryId = category.Id,
            Category = category
        };
        product.ReceiveStock(warehouse1.Id, 5, "test");
        product.ReceiveStock(warehouse2.Id, 7, "test");
        var invoice = new Invoice
        {
            Id = 1,
            InvoiceNumber = "FTR-TEST",
            CustomerId = customer.Id,
            Customer = customer,
            WarehouseId = warehouse1.Id,
            Warehouse = warehouse1,
            CreatedByUserId = user.Id,
            CreatedByUser = user,
            Items =
            [
                new InvoiceItem
                {
                    Id = 1,
                    ProductId = product.Id,
                    Product = product,
                    ProductCode = product.Code.Value,
                    ProductName = product.Name,
                    Quantity = 1,
                    UnitPrice = 10
                }
            ]
        };
        context.AddRange(category, warehouse1, warehouse2, customer, user, product, invoice);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var repository = new InvoiceRepository(context);
        var read = await repository.GetByIdWithItemsAsync(invoice.Id, CancellationToken.None);

        Assert.NotNull(read);
        Assert.Equal(2, Assert.Single(read!.Items).Product!.StockLevels.Count);
        Assert.Empty(context.ChangeTracker.Entries());

        var write = await repository.GetByIdWithItemsForUpdateAsync(invoice.Id);

        Assert.NotNull(write);
        Assert.Contains(context.ChangeTracker.Entries(), entry => entry.Entity is Invoice);
        Assert.Contains(context.ChangeTracker.Entries(), entry => entry.Entity is StockLevel);
    }
}
