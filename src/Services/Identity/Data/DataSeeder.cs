using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using Svara.Identity.Application;
using Svara.Identity.Application.Services;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Svara.Identity.Data;

public static class DataSeeder
{
    public static async Task SeedAsync(IServiceProvider services, IWebHostEnvironment env)
    {
        await SeedAdminRoleAsync(services);
        await SeedAdminUserAsync(services);

        var appManager   = services.GetRequiredService<IOpenIddictApplicationManager>();
        var scopeManager = services.GetRequiredService<IOpenIddictScopeManager>();
        var config       = services.GetRequiredService<IConfiguration>();

        var redirectUris             = config.GetSection("Oidc:RedirectUris").Get<string[]>()             ?? [];
        var postLogoutRedirectUris   = config.GetSection("Oidc:PostLogoutRedirectUris").Get<string[]>()   ?? [];

        await UpsertScopeAsync(scopeManager, new OpenIddictScopeDescriptor
        {
            Name        = "game",
            DisplayName = "Game API access",
            Resources   = { "game-api" },
        });

        await UpsertScopeAsync(scopeManager, new OpenIddictScopeDescriptor
        {
            Name        = "stats",
            DisplayName = "Stats API access",
            Resources   = { "stats-api" },
        });

        await UpsertScopeAsync(scopeManager, new OpenIddictScopeDescriptor
        {
            Name        = "chat",
            DisplayName = "Chat API access",
            Resources   = { "chat-api" },
        });

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId    = "svara-spa",
            DisplayName = "Svara SPA",
            ConsentType = ConsentTypes.Implicit,
            ClientType  = ClientTypes.Public,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.Endpoints.Logout,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.Prefixes.GrantType + Svara.Identity.Application.GuestGrantHandler.GrantType,
                Permissions.ResponseTypes.Code,
                Permissions.Prefixes.Scope + Scopes.OpenId,
                Permissions.Scopes.Email,
                Permissions.Scopes.Profile,
                Permissions.Prefixes.Scope + Scopes.OfflineAccess,
                Permissions.Prefixes.Scope + "game",
                Permissions.Prefixes.Scope + "stats",
                Permissions.Prefixes.Scope + "chat",
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };

        foreach (var uri in redirectUris)
            descriptor.RedirectUris.Add(new Uri(uri));

        foreach (var uri in postLogoutRedirectUris)
            descriptor.PostLogoutRedirectUris.Add(new Uri(uri));

        var existing = await appManager.FindByClientIdAsync("svara-spa");
        if (existing is null)
            await appManager.CreateAsync(descriptor);
        else
            await appManager.UpdateAsync(existing, descriptor);

        await SeedDevCliClientAsync(appManager, env);

        var botOptions = services.GetRequiredService<IOptions<BotAccountsOptions>>().Value;
        await SeedBotsClientAsync(appManager, botOptions);
        await services.GetRequiredService<BotAccountSeeder>().SeedAsync();
    }

    /// <summary>
    /// The confidential client Svara.Bots signs its bot accounts in with. It exists only while
    /// bots are configured: removing the secret from the environment deletes it, so no bot can
    /// get a token any more.
    /// </summary>
    private static async Task SeedBotsClientAsync(
        IOpenIddictApplicationManager appManager, BotAccountsOptions options)
    {
        var existing = await appManager.FindByClientIdAsync(BotAccountsOptions.ClientId);

        if (!options.IsConfigured)
        {
            if (existing is not null) await appManager.DeleteAsync(existing);
            return;
        }

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId     = BotAccountsOptions.ClientId,
            ClientSecret = options.ClientSecret,
            DisplayName  = "Svara house bots",
            ClientType   = ClientTypes.Confidential,
            Permissions  =
            {
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.Password,
                Permissions.Prefixes.Scope + Scopes.OpenId,
                Permissions.Scopes.Profile,
                Permissions.Prefixes.Scope + "game",
            },
        };

        if (existing is null)
            await appManager.CreateAsync(descriptor);
        else
            await appManager.UpdateAsync(existing, descriptor);
    }

    private static async Task SeedDevCliClientAsync(
        IOpenIddictApplicationManager appManager, IWebHostEnvironment env)
    {
        if (!env.IsDevelopment())
            return;

        var devCli = new OpenIddictApplicationDescriptor
        {
            ClientId     = "svara-dev-cli",
            ClientSecret = "dev-cli-secret",
            DisplayName  = "Svara Dev CLI (development only)",
            ClientType   = ClientTypes.Confidential,
            Permissions  =
            {
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.Password,
                Permissions.GrantTypes.RefreshToken,
                Permissions.Prefixes.Scope + Scopes.OpenId,
                Permissions.Scopes.Email,
                Permissions.Scopes.Profile,
                Permissions.Prefixes.Scope + "game",
                Permissions.Prefixes.Scope + "stats",
                Permissions.Prefixes.Scope + "chat",
            },
        };

        var existing = await appManager.FindByClientIdAsync("svara-dev-cli");
        if (existing is null)
            await appManager.CreateAsync(devCli);
        else
            await appManager.UpdateAsync(existing, devCli);
    }

    private static async Task SeedAdminRoleAsync(IServiceProvider services)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync("Admin"))
            await roleManager.CreateAsync(new IdentityRole("Admin"));
    }

    private static async Task SeedAdminUserAsync(IServiceProvider services)
    {
        var config      = services.GetRequiredService<IConfiguration>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        var email    = config["Admin:Email"];
        var password = config["Admin:Password"];

        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(password))
            return;

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            if (!await userManager.IsInRoleAsync(existing, "Admin"))
                await userManager.AddToRoleAsync(existing, "Admin");
            return;
        }

        var user = new ApplicationUser
        {
            UserName       = "admin",
            Email          = email,
            EmailConfirmed = true,
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Failed to seed admin user: {string.Join(", ", result.Errors.Select(e => e.Description))}");

        await userManager.AddToRoleAsync(user, "Admin");
    }

    private static async Task UpsertScopeAsync(IOpenIddictScopeManager manager, OpenIddictScopeDescriptor descriptor)
    {
        var existing = await manager.FindByNameAsync(descriptor.Name!);
        if (existing is null)
            await manager.CreateAsync(descriptor);
        else
            await manager.UpdateAsync(existing, descriptor);
    }
}
