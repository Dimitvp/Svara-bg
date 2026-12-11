using System.ComponentModel.DataAnnotations;
using Svara.Identity.Application.Registration;

namespace Svara.Identity.Models;

public sealed record RegisterRequest(
    [Required, EmailAddress]          string Email,
    [Required, MinLength(8)]          string Password,
    [Required, StringLength(32, MinimumLength = 3)] string DisplayName,
    string? DefaultAvatarUrl = null,
    string? FormToken        = null,
    string? TurnstileToken   = null,
    string? Website          = null) : IRegistrationProof;
