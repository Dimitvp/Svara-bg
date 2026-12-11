using Svara.Identity.Application;

namespace Svara.Identity.Infrastructure;

// Development-only stand-in for SmtpEmailSender. Logs instead of sending, so local
// Docker runs never need real Brevo credentials and never send real mail while testing
// the forgot-password / contact flows.
internal sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(ILogger<LoggingEmailSender> logger)
    {
        _logger = logger;
    }

    public Task SendAsync(string to, string subject, string htmlBody, string? replyTo = null, CancellationToken ct = default)
    {
        _logger.LogInformation(
            "[DEV EMAIL] To: {To} | ReplyTo: {ReplyTo} | Subject: {Subject}\n{Body}",
            to, replyTo ?? "(none)", subject, htmlBody);
        return Task.CompletedTask;
    }
}
