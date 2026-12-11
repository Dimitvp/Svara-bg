using System.ComponentModel.DataAnnotations;

namespace Svara.Identity.Models;

public sealed record UpdateUsernameRequest(
    [Required, StringLength(32, MinimumLength = 3)] string Username);
