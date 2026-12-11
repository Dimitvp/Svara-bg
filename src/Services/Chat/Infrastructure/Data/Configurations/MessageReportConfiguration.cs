using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Svara.Chat.Domain;

namespace Svara.Chat.Infrastructure.Data.Configurations;

internal sealed class MessageReportConfiguration : IEntityTypeConfiguration<MessageReport>
{
    public void Configure(EntityTypeBuilder<MessageReport> builder)
    {
        builder.HasKey(r => r.Id);

        builder.Property(r => r.ReporterId).IsRequired();
        builder.Property(r => r.MessageId).IsRequired();
        builder.Property(r => r.Reason).IsRequired().HasMaxLength(500);
        builder.Property(r => r.CreatedAt).HasColumnType("timestamp with time zone");
        builder.Property(r => r.IsReviewed).IsRequired();

        // Powers moderation queue: filter pending reports by review status.
        builder.HasIndex(r => r.IsReviewed);

        // One report per (reporter, message) — prevents duplicate submissions.
        builder.HasIndex(r => new { r.ReporterId, r.MessageId }).IsUnique();
    }
}
