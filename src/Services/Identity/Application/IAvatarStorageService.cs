using Microsoft.AspNetCore.Http;

namespace Svara.Identity.Application;

public interface IAvatarStorageService
{
    Task<string>  SaveAsync(string userId, IFormFile file, CancellationToken ct = default);
    void          DeleteIfManaged(string? avatarUrl);
}
