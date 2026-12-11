using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Svara.Admin.Application.Services;
using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Infrastructure.Security;

/// <summary>
/// Issues and validates the Admin service's own signed JWTs. Deliberately not the Identity/OpenIddict
/// issuer: admin operator accounts are a separate identity plane from player accounts (see
/// <see cref="AdminUser"/>), so there is nothing for Identity's authority to validate against.
/// </summary>
public sealed class JwtTokenService : IJwtTokenService
{
    private const string PurposeClaimType = "purpose";
    private readonly SymmetricSecurityKey _signingKey;
    private readonly string _issuer;

    public JwtTokenService(IConfiguration config)
    {
        var keyValue = config["Admin:JwtSigningKey"]
            ?? throw new InvalidOperationException("Admin:JwtSigningKey is not configured.");
        _signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(keyValue));
        _issuer     = "svara-admin";
    }

    public string IssueToken(AdminUser adminUser, AdminTokenPurpose purpose, TimeSpan lifetime)
    {
        var handler = new JwtSecurityTokenHandler();
        var now = DateTime.UtcNow;

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _issuer,
            claims:
            [
                new Claim(JwtRegisteredClaimNames.Sub, adminUser.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(PurposeClaimType, purpose.ToString()),
            ],
            notBefore: now,
            expires: now.Add(lifetime),
            signingCredentials: new SigningCredentials(_signingKey, SecurityAlgorithms.HmacSha256));

        return handler.WriteToken(token);
    }

    public (Guid AdminUserId, AdminTokenPurpose Purpose)? Validate(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return null;

        // Without this, JwtSecurityTokenHandler silently remaps "sub" to the long
        // ClaimTypes.NameIdentifier URI (its legacy default inbound claim map), so looking the
        // claim back up by the literal "sub"/JwtRegisteredClaimNames.Sub type below would find
        // nothing and every token would appear invalid.
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var parameters = new TokenValidationParameters
        {
            ValidateIssuer           = true,
            ValidIssuer              = _issuer,
            ValidateAudience         = true,
            ValidAudience            = _issuer,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey         = _signingKey,
            ValidateLifetime         = true,
            ClockSkew                = TimeSpan.FromSeconds(30),
        };

        try
        {
            var principal = handler.ValidateToken(token, parameters, out _);
            var sub = principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            var purpose = principal.FindFirstValue(PurposeClaimType);

            if (!Guid.TryParse(sub, out var adminUserId))
                return null;
            if (!Enum.TryParse<AdminTokenPurpose>(purpose, out var parsedPurpose))
                return null;

            return (adminUserId, parsedPurpose);
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException or FormatException)
        {
            // Malformed/garbage input reaches here as ArgumentException/FormatException, not just
            // SecurityTokenException (e.g. JwtSecurityTokenHandler rejecting a non-JWT-shaped string).
            // An invalid pending/step-up token is caller error (401), never a 500.
            return null;
        }
    }
}
