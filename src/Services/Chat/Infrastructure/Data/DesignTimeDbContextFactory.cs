using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Svara.Chat.Infrastructure.Data;

// Used only by dotnet-ef tooling — never runs in production.
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ChatDbContext>
{
    public ChatDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ChatDbContext>()
            .UseNpgsql("Host=localhost;Port=5435;Database=svara_chat;Username=svara;Password=SvaraLocal123!")
            .Options;
        return new ChatDbContext(options);
    }
}
