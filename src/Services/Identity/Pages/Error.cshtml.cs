using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
// GetOpenIddictServerResponse() lives in the bare Microsoft.AspNetCore namespace
// (OpenIddict's convention for framework-integration extension methods).
using Microsoft.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Svara.Identity.Pages;

public sealed class ErrorModel : PageModel
{
    private readonly ILogger<ErrorModel> _logger;
    private readonly IConfiguration      _config;

    public ErrorModel(ILogger<ErrorModel> logger, IConfiguration config)
    {
        _logger = logger;
        _config = config;
    }

    public int    HttpStatusCode { get; private set; }
    public string FriendlyTitle { get; private set; } = "Нещо се обърка";
    public string FriendlyBody  { get; private set; } = "Възникна грешка. Опитай отново след малко.";

    public string FrontendUrl =>
        (_config["FrontendUrl"] ?? "http://localhost:4200").TrimEnd('/');

    public IActionResult OnGet(int? code)
    {
        HttpStatusCode = code ?? 500;

        var oidcResponse      = HttpContext.GetOpenIddictServerResponse();
        var reExecuteFeature  = HttpContext.Features.Get<IStatusCodeReExecuteFeature>();
        var exceptionFeature  = HttpContext.Features.Get<IExceptionHandlerFeature>();
        var originalPath      = reExecuteFeature is not null
            ? $"{reExecuteFeature.OriginalPathBase}{reExecuteFeature.OriginalPath}{reExecuteFeature.OriginalQueryString}"
            : exceptionFeature?.Path ?? Request.Path.Value;

        // Log the real detail server-side; none of this reaches the response body below.
        if (exceptionFeature?.Error is { } exception)
        {
            _logger.LogError(exception,
                "Unhandled exception on {Path} (status {StatusCode})", originalPath, HttpStatusCode);
        }
        else if (!string.IsNullOrEmpty(oidcResponse?.Error))
        {
            _logger.LogWarning(
                "OpenIddict request rejected on {Path}: {Error} - {ErrorDescription}",
                originalPath, oidcResponse.Error, oidcResponse.ErrorDescription);
        }
        else
        {
            _logger.LogWarning("Unhandled status {StatusCode} on {Path}", HttpStatusCode, originalPath);
        }

        (FriendlyTitle, FriendlyBody) = (oidcResponse?.Error, HttpStatusCode) switch
        {
            (Errors.InvalidRequest, _) =>
                ("Невалидна заявка", "Връзката, която използва, вече не е валидна. Върни се към Свара.bg и опитай отново."),
            (Errors.InvalidClient, _) or (Errors.InvalidGrant, _) or (Errors.AccessDenied, _) =>
                ("Достъпът е отказан", "Сесията ти е изтекла или е невалидна. Влез отново."),
            (_, 401) => ("Нужно е да влезеш", "Влез в акаунта си, за да продължиш."),
            (_, 403) => ("Нямаш достъп", "Нямаш права за тази страница."),
            (_, 404) => ("Страницата не е намерена", "Провери адреса или се върни към Свара.bg."),
            (_, 429) => ("Твърде много опити", "Изчакай малко и опитай отново."),
            _        => ("Нещо се обърка", "Възникна грешка. Опитай отново след малко."),
        };

        // JSON API callers (fetch/HttpClient) never see raw exception/HTML — same friendly text, structured.
        if (!Request.Headers.Accept.ToString().Contains("text/html"))
        {
            return new ObjectResult(new ProblemDetails
            {
                Status = HttpStatusCode,
                Title  = FriendlyTitle,
                Detail = FriendlyBody,
            })
            { StatusCode = HttpStatusCode };
        }

        Response.StatusCode = HttpStatusCode;
        return Page();
    }
}
