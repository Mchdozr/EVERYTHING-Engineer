using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure.Repositories;

/// <summary>
/// Batch 6 fix#7 — GetPagedAsync soft-deleted (IsActive=false) müşterileri listeden
/// hariç tutmalı (soft-delete contract; repository'nin diğer yollarıyla tutarlı).
/// </summary>
public class CustomerRepositoryPagedActiveTests : IDisposable
{
    private readonly ApplicationDbContext _ctx;

    public CustomerRepositoryPagedActiveTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _ctx = new ApplicationDbContext(options);
    }

    public void Dispose() => _ctx.Dispose();

    [Fact]
    public async Task GetPagedAsync_ExcludesInactiveCustomers()
    {
        // Arrange — 1 aktif + 1 pasif (soft-deleted) müşteri.
        _ctx.Customers.Add(new Customer { Name = "Aktif Müşteri", IsActive = true });
        _ctx.Customers.Add(new Customer { Name = "Silinmiş Müşteri", IsActive = false });
        await _ctx.SaveChangesAsync();
        var repo = new CustomerRepository(_ctx);

        // Act
        var (items, totalCount) = await repo.GetPagedAsync(pageNumber: 1, pageSize: 20, searchTerm: null);

        // Assert — yalnız aktif müşteri listelenir; sayım da yalnız aktifleri kapsar.
        Assert.Equal(1, totalCount);
        Assert.Single(items);
        Assert.All(items, c => Assert.True(c.IsActive));
    }
}
