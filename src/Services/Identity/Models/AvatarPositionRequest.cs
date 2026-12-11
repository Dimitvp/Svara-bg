using System.ComponentModel.DataAnnotations;

namespace Svara.Identity.Models;

public sealed record AvatarPositionRequest(
    [Range(-2000, 0)]   int OffsetX,
    [Range(-2000, 0)]   int OffsetY,
    [Range(100,   250)] int Zoom);
