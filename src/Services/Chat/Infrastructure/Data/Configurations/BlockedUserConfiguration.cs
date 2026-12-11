using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Svara.Chat.Domain;

namespace Svara.Chat.Infrastructure.Data.Configurations;

internal sealed class BlockedUserConfiguration : IEntityTypeConfiguration<BlockedUser>
{
    public void Configure(EntityTypeBuilder<BlockedUser> builder)
    {
        builder.HasKey(b => new { b.BlockerId, b.BlockedId });

        builder.Property(b => b.BlockerId).IsRequired();
        builder.Property(b => b.BlockedId).IsRequired();
        builder.Property(b => b.CreatedAt).HasColumnType("timestamp with time zone");

        // Powers "is this user blocked?" look-ups by the blocker.
        builder.HasIndex(b => b.BlockerId);
    }
}
