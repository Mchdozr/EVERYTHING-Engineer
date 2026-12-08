using EstokDemo.Core.Entities;

namespace EstokDemo.Core.Interfaces;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(int id);
    Task<User?> GetByUsernameAsync(string username);
    Task<User?> GetByEmailAsync(string email);
    Task<IEnumerable<User>> GetAllAsync();
    Task<IReadOnlyList<string>> GetTelegramChatIdsByRolesAsync(
        IReadOnlyList<string>? roleNames,
        CancellationToken cancellationToken = default);
    Task<User> AddAsync(User user);
    Task UpdateAsync(User user);
    Task DeleteAsync(int id);
    Task<bool> ExistsAsync(int id);
}

