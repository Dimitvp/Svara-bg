using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Svara.Identity.Controllers;
using Svara.Identity.Models;

namespace Svara.Identity.Tests;

public sealed class ContactControllerTests
{
    private static (ContactController controller, FakeEmailSender emailSender) CreateController(bool isHuman = true)
    {
        var emailSender = new FakeEmailSender();
        var controller = new ContactController(emailSender, new FakeHumanVerifier(isHuman), new LoggerFactory())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        return (controller, emailSender);
    }

    [Fact]
    public async Task Submit_Sends_Email_To_Contact_Mailbox_With_ReplyTo_Visitor()
    {
        var (controller, emailSender) = CreateController();
        var request = new ContactRequest("Иван Иванов", "ivan@example.com", "Здравейте, имам въпрос.");

        var result = await controller.Submit(request, CancellationToken.None);

        result.Should().BeOfType<OkResult>();
        emailSender.SentTo.Should().Be("contact@svara.bg");
        emailSender.SentReplyTo.Should().Be("ivan@example.com");
        emailSender.SentBody.Should().Contain("Иван Иванов").And.Contain("Здравейте, имам въпрос.");
    }

    [Fact]
    public async Task Submit_With_Filled_Honeypot_Sends_Nothing()
    {
        var (controller, emailSender) = CreateController();
        var request = new ContactRequest("Bot", "bot@example.com", "spam", Honeypot: "filled-by-a-bot");

        var result = await controller.Submit(request, CancellationToken.None);

        result.Should().BeOfType<OkResult>();
        emailSender.SentTo.Should().BeNull();
    }

    [Fact]
    public async Task Submit_That_Fails_The_Human_Check_Sends_Nothing()
    {
        var (controller, emailSender) = CreateController(isHuman: false);
        var request = new ContactRequest("Bot", "bot@example.com", "spam", TurnstileToken: "forged");

        var result = await controller.Submit(request, CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
        emailSender.SentTo.Should().BeNull();
    }
}
