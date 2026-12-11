using Microsoft.AspNetCore.DataProtection;
using Svara.Admin.Application.Services;

namespace Svara.Admin.Infrastructure.Security;

/// <summary>
/// Encrypts TOTP secrets at rest using ASP.NET Core Data Protection, keyed to a purpose string so a
/// key compromise elsewhere in the app can't be replayed against these secrets.
/// </summary>
public sealed class DataProtectionSecretProtector : ISecretProtector
{
    private readonly IDataProtector _protector;

    public DataProtectionSecretProtector(IDataProtectionProvider provider) =>
        _protector = provider.CreateProtector("Svara.Admin.TotpSecret.v1");

    public string Encrypt(byte[] rawSecret) => _protector.Protect(Convert.ToBase64String(rawSecret));

    public byte[] Decrypt(string encrypted) => Convert.FromBase64String(_protector.Unprotect(encrypted));
}
