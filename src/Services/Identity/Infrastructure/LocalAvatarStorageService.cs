using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Svara.Identity.Application;

namespace Svara.Identity.Infrastructure;

internal sealed class LocalAvatarStorageService : IAvatarStorageService
{
    private readonly FileStorageOptions                 _opts;
    private readonly IWebHostEnvironment                _env;
    private readonly ILogger<LocalAvatarStorageService> _logger;

    public LocalAvatarStorageService(
        IOptions<FileStorageOptions>        opts,
        IWebHostEnvironment                 env,
        ILogger<LocalAvatarStorageService>  logger)
    {
        _opts   = opts.Value;
        _env    = env;
        _logger = logger;
    }

    private string AvatarDirectory =>
        Path.IsPathRooted(_opts.AvatarDirectory)
            ? _opts.AvatarDirectory
            : Path.Combine(_env.ContentRootPath, _opts.AvatarDirectory);

    public async Task<string> SaveAsync(string userId, IFormFile file, CancellationToken ct = default)
    {
        var mimeType = file.ContentType.ToLowerInvariant();

        await using var stream = file.OpenReadStream();

        await ValidateMagicBytesAsync(stream, mimeType, ct);

        stream.Seek(0, SeekOrigin.Begin);

        var ext       = ExtensionFor(mimeType);
        var fileName  = $"{userId}_{Guid.NewGuid():N}{ext}";
        var directory = AvatarDirectory;
        Directory.CreateDirectory(directory);

        var filePath = Path.Combine(directory, fileName);
        await using var output = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        await stream.CopyToAsync(output, ct);

        return $"/avatars/{fileName}";
    }

    public void DeleteIfManaged(string? avatarUrl)
    {
        if (string.IsNullOrEmpty(avatarUrl)) return;
        if (!avatarUrl.StartsWith("/avatars/", StringComparison.OrdinalIgnoreCase)) return;

        var fileName = Path.GetFileName(avatarUrl);
        if (string.IsNullOrEmpty(fileName)) return;

        var filePath = Path.Combine(AvatarDirectory, fileName);

        // Path traversal guard — GetFileName already strips directories, but verify anyway.
        if (!filePath.StartsWith(AvatarDirectory, StringComparison.OrdinalIgnoreCase)) return;

        try
        {
            if (File.Exists(filePath))
                File.Delete(filePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to delete old avatar file {FilePath}", filePath);
        }
    }

    private static async Task ValidateMagicBytesAsync(Stream stream, string mimeType, CancellationToken ct)
    {
        var header = new byte[12];
        var read   = await stream.ReadAsync(header.AsMemory(0, 12), ct);

        var valid = mimeType switch
        {
            "image/jpeg" => read >= 3
                         && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            "image/png"  => read >= 4
                         && header[0] == 0x89 && header[1] == 0x50
                         && header[2] == 0x4E && header[3] == 0x47,
            // RIFF....WEBP
            "image/webp" => read >= 12
                         && header[0] == 0x52 && header[1] == 0x49
                         && header[2] == 0x46 && header[3] == 0x46
                         && header[8] == 0x57 && header[9] == 0x45
                         && header[10] == 0x42 && header[11] == 0x50,
            _ => false
        };

        if (!valid)
            throw new AvatarValidationException("Съдържанието на файла не съответства на декларирания тип.");
    }

    private static string ExtensionFor(string mimeType) => mimeType switch
    {
        "image/jpeg" => ".jpg",
        "image/png"  => ".png",
        "image/webp" => ".webp",
        _            => throw new AvatarValidationException("Неразрешен тип файл.")
    };
}
