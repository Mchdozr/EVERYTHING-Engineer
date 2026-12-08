using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class WarehouseRepository : IWarehouseRepository
{
    private readonly ApplicationDbContext _context;

    public WarehouseRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Warehouse?> GetByIdAsync(int id)
    {
        // Soft-delete contract: deactivated warehouses must not be readable or
        // editable via direct id lookup, otherwise edit-only users keep mutating
        // decommissioned warehouses (and stock movements could be created
        // against them via downstream ExistsAsync gates).
        return await _context.Warehouses
            .FirstOrDefaultAsync(w => w.Id == id && w.IsActive);
    }

    public async Task<IEnumerable<Warehouse>> GetAllAsync()
    {
        return await _context.Warehouses.ToListAsync();
    }

    public async Task<IEnumerable<Warehouse>> GetActiveAsync()
    {
        return await _context.Warehouses
            .Where(w => w.IsActive)
            .ToListAsync();
    }

    public async Task<Warehouse> AddAsync(Warehouse warehouse)
    {
        await _context.Warehouses.AddAsync(warehouse);
        return warehouse;
    }

    public Task UpdateAsync(Warehouse warehouse)
    {
        _context.Warehouses.Update(warehouse);
        return Task.CompletedTask;
    }

    public async Task DeleteAsync(int id)
    {
        var warehouse = await _context.Warehouses.FindAsync(id);
        if (warehouse != null)
        {
            warehouse.IsActive = false;
        }
    }

    public async Task<bool> ExistsAsync(int id)
    {
        // FK validation must reject deactivated warehouses so other modules
        // (stock movements, sales orders, invoices) cannot reference a
        // decommissioned warehouse.
        return await _context.Warehouses.AnyAsync(w => w.Id == id && w.IsActive);
    }

    public async Task<bool> CodeExistsAsync(string code, int? excludeId = null)
    {
        return await _context.Warehouses
            .Where(w => w.IsActive && w.Code == code)
            .Where(w => excludeId == null || w.Id != excludeId)
            .AnyAsync();
    }
}

