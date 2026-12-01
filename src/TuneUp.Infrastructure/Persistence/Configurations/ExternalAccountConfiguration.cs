using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuneUp.Domain.Integrations;
using TuneUp.Domain.Users;

namespace TuneUp.Infrastructure.Persistence.Configurations;

public class ExternalAccountConfiguration : IEntityTypeConfiguration<ExternalAccount>
{
    public void Configure(EntityTypeBuilder<ExternalAccount> builder)
    {
        builder.ToTable("ExternalAccounts");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();

        builder.Property(a => a.Provider).HasConversion<string>().HasMaxLength(20).IsRequired();

        // One account per provider per user.
        builder.HasIndex(a => new { a.UserId, a.Provider }).IsUnique();

        builder.Property(a => a.ExternalUserId).HasMaxLength(128).IsRequired();
        builder.Property(a => a.ExternalDisplayName).HasMaxLength(200);

        // Data Protection ciphertext is several times longer than the token itself.
        builder.Property(a => a.AccessTokenEncrypted).IsRequired();
        builder.Property(a => a.RefreshTokenEncrypted).IsRequired();

        builder.Property(a => a.Scopes).HasMaxLength(500).IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
