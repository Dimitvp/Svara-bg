using System.ComponentModel.DataAnnotations;

namespace Svara.Identity.Models;

public sealed record ChangePasswordRequest(
    [Required] string CurrentPassword,
    [Required] string NewPassword);
