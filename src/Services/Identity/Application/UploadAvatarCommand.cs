using Microsoft.AspNetCore.Http;

namespace Svara.Identity.Application;

public sealed record UploadAvatarCommand(string UserId, IFormFile File);
