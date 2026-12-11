using System.ComponentModel.DataAnnotations;

namespace Svara.Identity.Models;

public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required]               string Password,
    string?                  ReturnUrl = null);
