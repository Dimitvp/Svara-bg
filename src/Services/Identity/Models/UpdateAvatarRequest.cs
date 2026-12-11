using System.ComponentModel.DataAnnotations;

namespace Svara.Identity.Models;

public sealed record UpdateAvatarRequest(
    [Url, MaxLength(512)] string? AvatarUrl);
