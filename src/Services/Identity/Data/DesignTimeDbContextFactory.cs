using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Svara.Identity.Data;

// Used only by dotnet-ef tooling — never runs in production.
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=svara_identity;Username=svara;Password=SvaraLocal123!")
            .UseOpenIddict()
            .Options;
        return new ApplicationDbContext(options);
    }
}
