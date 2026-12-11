using System.ComponentModel.DataAnnotations;

namespace Svara.Identity.Models;

public sealed record SetDefaultAvatarRequest(
    [Required] string AvatarUrl);
