using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Svara.Admin.Infrastructure.Data;

// Used only by dotnet-ef tooling, never runs in production.
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AdminDbContext>
{
    public AdminDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AdminDbContext>()
            .UseNpgsql("Host=localhost;Port=5436;Database=svara_admin;Username=svara;Password=SvaraLocal123!")
            .Options;
        return new AdminDbContext(options);
    }
}
