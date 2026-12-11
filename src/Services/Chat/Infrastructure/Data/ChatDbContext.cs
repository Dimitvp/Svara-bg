using Microsoft.EntityFrameworkCore;
using Svara.Chat.Domain;

namespace Svara.Chat.Infrastructure.Data;

public sealed class ChatDbContext : DbContext
{
    public ChatDbContext(DbContextOptions<ChatDbContext> options) : base(options) { }

    public DbSet<DirectMessage> DirectMessages  => Set<DirectMessage>();
    public DbSet<BlockedUser>   BlockedUsers    => Set<BlockedUser>();
    public DbSet<MessageReport> MessageReports  => Set<MessageReport>();
    public DbSet<Friendship>    Friendships     => Set<Friendship>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(ChatDbContext).Assembly);
}
