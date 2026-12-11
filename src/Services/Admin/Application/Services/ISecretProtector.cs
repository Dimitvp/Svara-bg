namespace Svara.Admin.Application.Services;

/// <summary>Encrypts/decrypts TOTP secrets at rest. Backed by ASP.NET Core Data Protection.</summary>
public interface ISecretProtector
{
    string Encrypt(byte[] rawSecret);
    byte[] Decrypt(string encrypted);
}
