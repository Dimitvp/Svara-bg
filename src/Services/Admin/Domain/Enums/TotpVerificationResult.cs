namespace Svara.Admin.Domain.Enums;

public enum TotpVerificationResult
{
    Success,
    InvalidCode,
    NotEnabled,
    LockedOut,
}
