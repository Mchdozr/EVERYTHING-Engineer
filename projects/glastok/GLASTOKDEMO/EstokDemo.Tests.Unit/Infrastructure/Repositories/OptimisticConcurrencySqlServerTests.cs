using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Application.Mappings;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// FON-15: eski veriyle açık kalmış form, arada başka kullanıcının yaptığı değişikliği ezmemeli
/// (denetimdeki senaryo: fiyat 250 → 100). Ürün katalog sürümüyle, müşteri SQL Server
/// rowversion'ıyla; <c>ESTOK_TEST_SQLSERVER</c> verilmezse atlanır.
/// </summary>
public sealed class OptimisticConcurrencySqlServerTests
{
    private static string? ServerConnection => Environment.GetEnvironmentVariable("ESTOK_TEST_SQLSERVER");

    [Fact]
    public async Task StaleProductAndCustomerForms_AreRejected_FreshFormsSucceed()
    {
        if (string.IsNullOrWhiteSpace(ServerConnection))
            return;

        var builder = new SqlConnectionStringBuilder(ServerConnection)
        {
            InitialCatalog = $"EstokLockTest_{Guid.NewGuid():N}"[..40]
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(builder.ConnectionString)
            .Options;

        await using (var setup = new ApplicationDbContext(options))
        {
            await setup.Database.MigrateAsync();
        }

        try
        {
            int productId, customerId;
            await using (var seed = new ApplicationDbContext(options))
            {
                var category = new Category { Name = "Kilit" };
                var product = new Product
                {
                    Code = "KLT-1",
                    Name = "Kilit Ürünü",
                    Category = category,
                    UnitPrice = Money.CreateTurkishLira(200m),
                    MinStockLevel = 0
                };
                var customer = new Customer { Name = "Kilit Müşterisi", Phone = "05000000000" };
                seed.AddRange(category, product, customer);
                await seed.SaveChangesAsync();
                productId = product.Id;
                customerId = customer.Id;
            }

            // İki sekme aynı ürün formunu açar; ikisi de aynı katalog sürümünü görür.
            var productForm = await ReadCatalogVersionAsync(options, productId);
            await UpdateProductAsync(options, productId, 250m, productForm);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                () => UpdateProductAsync(options, productId, 100m, productForm));
            Assert.Equal(250m, await ReadPriceAsync(options, productId));

            // Form açıkken ürün satılır/stok girer (RowVersion değişir): düzenleme haksız reddedilmez.
            var openForm = await ReadCatalogVersionAsync(options, productId);
            await using (var stock = new ApplicationDbContext(options))
            {
                var product = await stock.Products.SingleAsync(p => p.Id == productId);
                product.StockQuantity += 5;
                await stock.SaveChangesAsync();
            }
            await UpdateProductAsync(options, productId, 100m, openForm);

            // Sürüm göndermeyen eski API istemcileri etkilenmez.
            await UpdateProductAsync(options, productId, 120m, catalogVersion: null);
            Assert.Equal(120m, await ReadPriceAsync(options, productId));

            var customerForm = await ReadCustomerRowVersionAsync(options, customerId);
            await UpdateCustomerAsync(options, customerId, "05111111111", customerForm);
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
                () => UpdateCustomerAsync(options, customerId, "05222222222", customerForm));
            await using (var check = new ApplicationDbContext(options))
            {
                Assert.Equal("05111111111", await check.Customers.Where(c => c.Id == customerId)
                    .Select(c => c.Phone).SingleAsync());
            }
        }
        finally
        {
            await using var cleanup = new ApplicationDbContext(options);
            await cleanup.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public void ReadDtos_CarryRowVersionForEditForms()
    {
        var mapper = new MapperConfiguration(
                cfg =>
                {
                    cfg.AddProfile<ProductMappingProfile>();
                    cfg.AddProfile<CustomerMappingProfile>();
                },
                NullLoggerFactory.Instance)
            .CreateMapper();
        var version = new byte[] { 0, 0, 0, 0, 0, 0, 7, 209 };

        var edited = new Product { Code = "KLT-2", Name = "Sürümlü", UnitPrice = Money.CreateTurkishLira(1m) };
        edited.Update("KLT-2", "Sürümlü 2", null, null, 0, Money.CreateTurkishLira(2m), 0);
        var product = mapper.Map<ProductDto>(edited);
        var customer = mapper.Map<CustomerDto>(new Customer { Name = "Sürümlü", RowVersion = version });

        Assert.Equal(1, product.CatalogVersion);
        Assert.Equal(version, customer.RowVersion);
    }

    private static async Task<int> ReadCatalogVersionAsync(DbContextOptions<ApplicationDbContext> options, int productId)
    {
        await using var context = new ApplicationDbContext(options);
        return await context.Products.Where(p => p.Id == productId).Select(p => p.CatalogVersion).SingleAsync();
    }

    private static async Task<byte[]> ReadCustomerRowVersionAsync(DbContextOptions<ApplicationDbContext> options, int customerId)
    {
        await using var context = new ApplicationDbContext(options);
        return await context.Customers.Where(c => c.Id == customerId).Select(c => c.RowVersion).SingleAsync();
    }

    private static async Task<decimal> ReadPriceAsync(DbContextOptions<ApplicationDbContext> options, int productId)
    {
        await using var context = new ApplicationDbContext(options);
        return await context.Products.Where(p => p.Id == productId).Select(p => p.UnitPriceAmount).SingleAsync();
    }

    private static async Task UpdateProductAsync(
        DbContextOptions<ApplicationDbContext> options,
        int productId,
        decimal price,
        int? catalogVersion)
    {
        await using var context = new ApplicationDbContext(options);
        var categoryId = await context.Products.Where(p => p.Id == productId).Select(p => p.CategoryId).SingleAsync();
        var service = new ProductService(
            new ProductRepository(context),
            new CategoryRepository(context),
            CreateUnitOfWork(context),
            Mock.Of<IMapper>(),
            Mock.Of<INotificationService>(),
            new UnitOfMeasureRepository(context));

        await service.UpdateProductAsync(productId, new UpdateProductDto
        {
            Code = "KLT-1",
            Name = "Kilit Ürünü",
            CategoryId = categoryId,
            UnitPrice = price,
            MinStockLevel = 0,
            CatalogVersion = catalogVersion
        });
    }

    private static async Task UpdateCustomerAsync(
        DbContextOptions<ApplicationDbContext> options,
        int customerId,
        string phone,
        byte[]? rowVersion)
    {
        await using var context = new ApplicationDbContext(options);
        var service = new CustomerService(new CustomerRepository(context), CreateUnitOfWork(context), Mock.Of<IMapper>());

        await service.UpdateCustomerAsync(customerId, new UpdateCustomerDto
        {
            Type = (int)CustomerType.Individual,
            Name = "Kilit Müşterisi",
            Phone = phone,
            RowVersion = rowVersion
        });
    }

    private static UnitOfWork CreateUnitOfWork(ApplicationDbContext context)
    {
        var dispatcher = new Mock<IDomainEventDispatcher>();
        dispatcher
            .Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return new UnitOfWork(context, dispatcher.Object, NullLogger<UnitOfWork>.Instance);
    }
}
