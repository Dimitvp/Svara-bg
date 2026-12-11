using Svara.Admin.Domain.Entities;

namespace Svara.Admin.Application.Services;

public enum AdminTokenPurpose
{
    /// <summary>Issued after password check, before TOTP is verified. Cannot access any admin data.</summary>
    MfaPending,

    /// <summary>Full admin session, issued after password + TOTP both succeed.</summary>
    Session,

    /// <summary>
    /// Short-lived step-up token proving the operator re-entered their password just now, required
    /// on top of a valid session for sensitive actions (see CLAUDE.md dual-control policy).
    /// </summary>
    StepUp,
}

public interface IJwtTokenService
{
    string IssueToken(AdminUser adminUser, AdminTokenPurpose purpose, TimeSpan lifetime);

    /// <summary>Returns the admin id and purpose encoded in the token, or null if invalid/expired.</summary>
    (Guid AdminUserId, AdminTokenPurpose Purpose)? Validate(string token);
}
