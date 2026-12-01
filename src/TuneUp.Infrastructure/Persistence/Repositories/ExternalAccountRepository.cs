using Microsoft.EntityFrameworkCore;
using TuneUp.Application.Integrations.Spotify;
using TuneUp.Domain.Integrations;

namespace TuneUp.Infrastructure.Persistence.Repositories;

public sealed class ExternalAccountRepository(TuneUpDbContext db) : IExternalAccountRepository
{
    public Task<ExternalAccount?> GetAsync(Guid userId, MusicProvider provider, CancellationToken cancellationToken = default) =>
        db.ExternalAccounts.FirstOrDefaultAsync(a => a.UserId == userId && a.Provider == provider, cancellationToken);

    public void Add(ExternalAccount account) => db.ExternalAccounts.Add(account);

    public void Remove(ExternalAccount account) => db.ExternalAccounts.Remove(account);

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) => db.SaveChangesAsync(cancellationToken);
}
