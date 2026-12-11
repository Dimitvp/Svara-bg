using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Svara.Chat.Domain;

namespace Svara.Chat.Infrastructure.Data.Configurations;

internal sealed class DirectMessageConfiguration : IEntityTypeConfiguration<DirectMessage>
{
    public void Configure(EntityTypeBuilder<DirectMessage> builder)
    {
        builder.HasKey(m => m.Id);

        builder.Property(m => m.FromUserId).IsRequired();
        builder.Property(m => m.FromUserName).IsRequired();
        builder.Property(m => m.ToUserId).IsRequired();
        builder.Property(m => m.Content).IsRequired().HasMaxLength(1000);
        builder.Property(m => m.SentAt).HasColumnType("timestamp with time zone");
        builder.Property(m => m.IsRead).IsRequired();
        builder.Property(m => m.IsDeleted).IsRequired();

        // Powers inbox queries: all messages to a recipient, newest first.
        builder.HasIndex(m => new { m.ToUserId, m.SentAt })
               .IsDescending(false, true);

        // Powers conversation history: messages between two users, newest first.
        builder.HasIndex(m => new { m.FromUserId, m.ToUserId, m.SentAt })
               .IsDescending(false, false, true);
    }
}
