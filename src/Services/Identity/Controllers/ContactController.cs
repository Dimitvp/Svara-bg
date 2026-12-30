using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Svara.Identity.Application;
using Svara.Identity.Application.Registration;
using Svara.Identity.Models;

namespace Svara.Identity.Controllers;

[ApiController]
// Under /users/, not /contact: that is the page itself, and a proxy cannot tell the two apart by path.
[Route("users/contact")]
[EnableRateLimiting("Contact")]
public sealed class ContactController : ControllerBase
{
    private const string ContactMailbox = "contact@svara.bg";

    private readonly IEmailSender   _emailSender;
    private readonly IHumanVerifier _humanVerifier;
    private readonly ILogger        _audit;

    public ContactController(IEmailSender emailSender, IHumanVerifier humanVerifier, ILoggerFactory loggerFactory)
    {
        _emailSender   = emailSender;
        _humanVerifier = humanVerifier;
        _audit         = loggerFactory.CreateLogger("Audit");
    }

    [HttpPost]
    public async Task<IActionResult> Submit(ContactRequest request, CancellationToken ct)
    {
        // Hidden field a real visitor never fills in. Silently accept to avoid
        // teaching bots that they were detected.
        if (!string.IsNullOrEmpty(request.Honeypot))
            return Ok();

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!await _humanVerifier.VerifyAsync(request.TurnstileToken, ip, ct))
        {
            _audit.LogInformation("Contact form blocked (turnstile) from {Ip}", ip);
            return BadRequest(HumanCheck.FailedMessage);
        }

        var messageHtml = WebUtility.HtmlEncode(request.Message).Replace("\n", "<br/>");

        await _emailSender.SendAsync(
            ContactMailbox,
            "Ново съобщение от Свара.bg",
            $"""
            <p><strong>От:</strong> {WebUtility.HtmlEncode(request.Name)} ({WebUtility.HtmlEncode(request.Email)})</p>
            <p>{messageHtml}</p>
            """,
            replyTo: request.Email);

        _audit.LogInformation("Contact form submitted by {Email} from {Ip}", request.Email, ip);
        return Ok();
    }
}
