using Microsoft.Extensions.Options;
using Svara.Identity.Data;

namespace Svara.Identity.Application;

public sealed class UploadAvatarCommandHandler
{
    private readonly IAvatarStorageService _storage;
    private readonly ApplicationDbContext  _db;
    private readonly FileStorageOptions    _opts;

    public UploadAvatarCommandHandler(
        IAvatarStorageService           storage,
        ApplicationDbContext            db,
        IOptions<FileStorageOptions>    opts)
    {
        _storage = storage;
        _db      = db;
        _opts    = opts.Value;
    }

    public async Task<string> HandleAsync(UploadAvatarCommand command, CancellationToken ct = default)
    {
        var file = command.File;

        if (file.Length == 0)
            throw new AvatarValidationException("Файлът е празен.");

        if (file.Length > _opts.MaxFileSizeBytes)
            throw new AvatarValidationException(
                $"Файлът надвишава максималния размер от {_opts.MaxFileSizeBytes / 1_048_576} MB.");

        var mimeType = file.ContentType?.ToLowerInvariant() ?? string.Empty;
        if (!_opts.AllowedMimeTypes.Contains(mimeType))
            throw new AvatarValidationException("Неразрешен тип файл. Разрешени са JPEG, PNG и WebP.");

        var profile = await _db.UserProfiles.FindAsync(new object[] { command.UserId }, ct)
            ?? throw new InvalidOperationException("Профилът не е намерен.");

        var oldUrl = profile.AvatarUrl;
        var newUrl = await _storage.SaveAsync(command.UserId, file, ct);

        profile.AvatarUrl     = newUrl;
        profile.AvatarOffsetX = null;
        profile.AvatarOffsetY = null;
        profile.AvatarZoom    = null;
        await _db.SaveChangesAsync(ct);

        _storage.DeleteIfManaged(oldUrl);

        return newUrl;
    }
}
