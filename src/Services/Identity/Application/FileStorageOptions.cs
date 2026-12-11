namespace Svara.Identity.Application;

public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";

    public string   AvatarDirectory  { get; init; } = "wwwroot/avatars";
    public long     MaxFileSizeBytes  { get; init; } = 2_097_152;
    public string[] AllowedMimeTypes  { get; init; } = ["image/jpeg", "image/png", "image/webp"];
}
