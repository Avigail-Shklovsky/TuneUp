using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TuneUp.Application.Auth;
using TuneUp.Domain.Users;

namespace TuneUp.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(TuneUpDbContext db) : IUserRepository
{
    // SQL Server error numbers for unique constraint / unique index violations.
    private const int UniqueConstraintViolation = 2627;
    private const int UniqueIndexViolation = 2601;

    public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail, cancellationToken);

    public Task<bool> EmailExistsAsync(string normalizedEmail, CancellationToken cancellationToken = default) =>
        db.Users.AnyAsync(u => u.Email == normalizedEmail, cancellationToken);

    public async Task<bool> TryAddAsync(User user, CancellationToken cancellationToken = default)
    {
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: UniqueConstraintViolation or UniqueIndexViolation })
        {
            db.Entry(user).State = EntityState.Detached;
            return false;
        }
    }
}
