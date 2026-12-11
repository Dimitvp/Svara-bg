using Microsoft.EntityFrameworkCore;
using Svara.Stats.Domain.Entities;

namespace Svara.Stats.Infrastructure.Data;

public sealed class StatsDbContext : DbContext
{
    public StatsDbContext(DbContextOptions<StatsDbContext> options) : base(options) { }

    public DbSet<PlayerStats>      PlayerStats      => Set<PlayerStats>();
    public DbSet<RoundRecord>      RoundRecords     => Set<RoundRecord>();
    public DbSet<RoundParticipant> RoundParticipants => Set<RoundParticipant>();
    public DbSet<ProcessedEvent>   ProcessedEvents  => Set<ProcessedEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlayerStats>(e =>
        {
            e.HasKey(p => p.PlayerId);
            e.Property(p => p.DisplayName).IsRequired().HasMaxLength(100);
            e.Property(p => p.TotalChipsIn).HasColumnType("numeric(18,2)");
            e.Property(p => p.TotalChipsOut).HasColumnType("numeric(18,2)");
            e.Property(p => p.NetChips).HasColumnType("numeric(18,2)");
            e.Property(p => p.BestCombination).HasConversion<string>().HasMaxLength(50);
            // Descending index supports ORDER BY NetChips DESC for leaderboard.
            e.HasIndex(p => p.NetChips).IsDescending(true);
        });

        modelBuilder.Entity<RoundRecord>(e =>
        {
            e.HasKey(r => r.RoundId);
            e.Property(r => r.PotSize).HasColumnType("numeric(18,2)");
            e.Property(r => r.ThreeSevensVariant).HasConversion<string>().HasMaxLength(50);
            // Descending index supports period-filtered leaderboard queries.
            e.HasIndex(r => r.OccurredAt).IsDescending(true);
        });

        modelBuilder.Entity<RoundParticipant>(e =>
        {
            e.HasKey(p => new { p.RoundId, p.PlayerId });
            e.Property(p => p.ChipsIn).HasColumnType("numeric(18,2)");
            e.Property(p => p.ChipsOut).HasColumnType("numeric(18,2)");
            e.Property(p => p.NetChips).HasColumnType("numeric(18,2)");
            e.Property(p => p.Combination).HasConversion<string>().HasMaxLength(50);
            e.HasOne(p => p.Round)
             .WithMany(r => r.Participants)
             .HasForeignKey(p => p.RoundId);
            e.HasOne(p => p.Player)
             .WithMany(p => p.Participations)
             .HasForeignKey(p => p.PlayerId);
            // Supports GROUP BY PlayerId for period-filtered leaderboard aggregates.
            e.HasIndex(p => p.PlayerId);
        });

        modelBuilder.Entity<ProcessedEvent>(e =>
        {
            e.HasKey(p => p.EventId);
            e.Property(p => p.ProcessedAt).IsRequired();
        });
    }
}
