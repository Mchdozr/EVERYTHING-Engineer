using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class CategoryRepository : ICategoryRepository
{
    private readonly ApplicationDbContext _context;

    public CategoryRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Category?> GetByIdAsync(int id)
    {
        // Soft-delete contract: GetByIdAsync hides deactivated categories so
        // edit-only callers cannot mutate or resurrect a deleted category.
        return await _context.Categories
            .FirstOrDefaultAsync(c => c.Id == id && c.IsActive);
    }

    public async Task<IEnumerable<Category>> GetAllAsync()
    {
        return await _context.Categories.ToListAsync();
    }

    public async Task<IEnumerable<Category>> GetActiveAsync()
    {
        return await _context.Categories
            .Where(c => c.IsActive)
            .ToListAsync();
    }

    public async Task<Category> AddAsync(Category category)
    {
        await _context.Categories.AddAsync(category);
        return category;
    }

    public Task UpdateAsync(Category category)
    {
        _context.Categories.Update(category);
        return Task.CompletedTask;
    }

    public async Task DeleteAsync(int id)
    {
        var category = await _context.Categories.FindAsync(id);
        if (category != null)
        {
            category.IsActive = false;
        }
    }

    public async Task<bool> ExistsAsync(int id)
    {
        // FK validation must reject deactivated categories — otherwise products
        // can be silently attached to a soft-deleted category, bypassing the
        // CanDeleteCategories permission boundary.
        return await _context.Categories.AnyAsync(c => c.Id == id && c.IsActive);
    }

    public async Task<bool> NameExistsAsync(string name, int? excludeId = null)
    {
        return await _context.Categories
            .Where(c => c.IsActive && c.Name == name)
            .Where(c => excludeId == null || c.Id != excludeId)
            .AnyAsync();
    }
}

