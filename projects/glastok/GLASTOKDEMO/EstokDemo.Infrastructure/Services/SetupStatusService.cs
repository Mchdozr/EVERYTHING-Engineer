using EstokDemo.Application.DTOs;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Services;

/// <summary>ÜRN-05: kurulum sihirbazının adım durumları.</summary>
public sealed class SetupStatusService
{
    private readonly ApplicationDbContext _context;

    public SetupStatusService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<SetupStatusDto> GetAsync(CancellationToken cancellationToken)
    {
        return new SetupStatusDto
        {
            CompanyProfileComplete = await _context.CompanyProfiles.AsNoTracking()
                .AnyAsync(p => p.IsActive && p.CompanyTitle != "" && p.TaxNumber != "", cancellationToken),
            WarehouseCount = await _context.Warehouses.AsNoTracking().CountAsync(w => w.IsActive, cancellationToken),
            CategoryCount = await _context.Categories.AsNoTracking().CountAsync(c => c.IsActive, cancellationToken),
            ProductCount = await _context.Products.AsNoTracking().CountAsync(p => p.IsActive, cancellationToken),
            HasOpeningStock = await _context.StockLevels.AsNoTracking().AnyAsync(l => l.Quantity > 0, cancellationToken),
            UserCount = await _context.Users.AsNoTracking().CountAsync(u => u.IsActive, cancellationToken),
            CustomerCount = await _context.Customers.AsNoTracking().CountAsync(c => c.IsActive, cancellationToken),
            LastOrderNumber = await _context.SalesOrders.AsNoTracking()
                .OrderByDescending(o => o.Id).Select(o => o.OrderNumber).FirstOrDefaultAsync(cancellationToken),
            LastInvoiceNumber = await _context.Invoices.AsNoTracking()
                .OrderByDescending(i => i.Id).Select(i => i.InvoiceNumber).FirstOrDefaultAsync(cancellationToken)
        };
    }
}
