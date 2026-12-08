using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Repositories;

public class UserRepository : IUserRepository
{
    private readonly ApplicationDbContext _context;

    public UserRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<User?> GetByIdAsync(int id)
    {
        return await _context.Users.FindAsync(id);
    }

    public async Task<User?> GetByUsernameAsync(string username)
    {
        return await _context.Users.FirstOrDefaultAsync(u => u.Username == username);
    }

    public async Task<User?> GetByEmailAsync(string email)
    {
        return await _context.Users.FirstOrDefaultAsync(u => u.Email == email);
    }

    public async Task<IEnumerable<User>> GetAllAsync()
    {
        return await _context.Users.AsNoTracking().ToListAsync();
    }

    public async Task<IReadOnlyList<string>> GetTelegramChatIdsByRolesAsync(
        IReadOnlyList<string>? roleNames,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Users.AsNoTracking()
            .Where(u => u.IsActive
                        && u.TelegramNotificationsEnabled
                        && u.TelegramChatId != null
                        && u.TelegramChatId != "");

        if (roleNames is { Count: > 0 })
        {
            var roles = new List<UserRole>();
            foreach (var name in roleNames)
            {
                if (Enum.TryParse<UserRole>(name, ignoreCase: true, out var role))
                    roles.Add(role);
            }

            if (roles.Count == 0)
                return Array.Empty<string>();

            query = query.Where(u => roles.Contains(u.Role));
        }

        return await query
            .Select(u => u.TelegramChatId!)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task<User> AddAsync(User user)
    {
        await _context.Users.AddAsync(user);
        return user;
    }

    public Task UpdateAsync(User user)
    {
        _context.Users.Update(user);
        return Task.CompletedTask;
    }

    public async Task DeleteAsync(int id)
    {
        var user = await _context.Users.FindAsync(id);
        if (user != null)
        {
            user.IsActive = false;
        }
    }

    public async Task<bool> ExistsAsync(int id)
    {
        return await _context.Users.AnyAsync(u => u.Id == id);
    }
}

