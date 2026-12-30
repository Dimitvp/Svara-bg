using System.ComponentModel.DataAnnotations;

namespace Svara.Identity.Models;

public sealed record ContactRequest(
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Required, EmailAddress]                          string Email,
    [Required, StringLength(4000, MinimumLength = 1)] string Message,
    string? Honeypot       = null,
    string? TurnstileToken = null);
