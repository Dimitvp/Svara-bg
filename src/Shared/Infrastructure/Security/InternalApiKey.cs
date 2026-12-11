using System.Security.Cryptography;
using System.Text;

namespace Svara.Shared.Infrastructure.Security;

/// <summary>
/// Helpers for validating the shared <c>X-Internal-Key</c> header used on service-to-service
/// (non-user) endpoints such as chip adjustment and player snapshots.
/// </summary>
public static class InternalApiKey
{
    public const string HeaderName = "X-Internal-Key";

    /// <summary>
    /// Constant-time comparison of a caller-supplied key against the configured secret.
    /// Returns false for a null/empty supplied value or any mismatch (including differing lengths).
    /// </summary>
    public static bool Matches(string? provided, string configured)
    {
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(configured))
            return false;

        var providedBytes  = Encoding.UTF8.GetBytes(provided);
        var configuredBytes = Encoding.UTF8.GetBytes(configured);
        return CryptographicOperations.FixedTimeEquals(providedBytes, configuredBytes);
    }
}
