using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Svara.Chat.Domain;

namespace Svara.Chat.Infrastructure.Data.Configurations;

internal sealed class FriendshipConfiguration : IEntityTypeConfiguration<Friendship>
{
    public void Configure(EntityTypeBuilder<Friendship> builder)
    {
        builder.HasKey(f => f.Id);

        builder.Property(f => f.RequesterId).IsRequired();
        builder.Property(f => f.RequesterName).IsRequired().HasMaxLength(256);
        builder.Property(f => f.AddresseeId).IsRequired();
        builder.Property(f => f.AddresseeName).HasMaxLength(256);
        builder.Property(f => f.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(f => f.RespondedAt).HasColumnType("timestamp with time zone");

        builder.Property(f => f.Status)
            .HasConversion<string>()
            .HasMaxLength(20);

        // Prevent duplicate requests in either direction.
        builder.HasIndex(f => new { f.RequesterId, f.AddresseeId }).IsUnique();

        // Fast lookup: all friendships for an addressee.
        builder.HasIndex(f => f.AddresseeId);

        // Pending invites for a given addressee.
        builder.HasIndex(f => new { f.Status, f.AddresseeId });
    }
}
