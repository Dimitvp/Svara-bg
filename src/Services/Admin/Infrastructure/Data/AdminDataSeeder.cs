using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Infrastructure.Data;

public sealed record AdminSeedAccount(string Email, string DisplayName, string Password);

/// <summary>
/// Creates the operator accounts configured under <c>Admin:Accounts</c> (env: <c>Admin__Accounts__0__...</c>)
/// on first startup, mirroring Identity's own <c>Admin:Email</c>/<c>Admin:Password</c> seeding
/// convention. Existing accounts (matched by email) are left untouched: this never resets a password
/// or re-enrolls 2FA for an account that's already set up.
/// </summary>
public sealed class AdminDataSeeder
{
    private readonly AdminDbContext _db;
    private readonly IConfiguration _config;
    private readonly ILogger<AdminDataSeeder> _logger;
    private readonly PasswordHasher<AdminUser> _passwordHasher = new();

    public AdminDataSeeder(AdminDbContext db, IConfiguration config, ILogger<AdminDataSeeder> logger)
    {
        _db      = db;
        _config  = config;
        _logger  = logger;
    }

    public async Task SeedAsync(CancellationToken ct)
    {
        var accounts = _config.GetSection("Admin:Accounts").Get<List<AdminSeedAccount>>() ?? [];

        foreach (var account in accounts)
        {
            if (string.IsNullOrWhiteSpace(account.Email) || string.IsNullOrWhiteSpace(account.Password))
                continue;

            var exists = await _db.AdminUsers.AnyAsync(a => a.Email == account.Email, ct);
            if (exists)
                continue;

            var user = AdminUser.Create(account.Email, account.DisplayName, passwordHash: string.Empty);
            user.ChangePasswordHash(_passwordHasher.HashPassword(user, account.Password));
            _db.AdminUsers.Add(user);
            _logger.LogInformation("Seeded admin account {Email}.", account.Email);
        }

        await _db.SaveChangesAsync(ct);
    }
}
