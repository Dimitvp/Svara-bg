using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Svara.Identity.Application.Registration;
using Svara.Identity.Infrastructure;

namespace Svara.Identity.Tests;

public sealed class TurnstileVerifierTests
{
    private static TurnstileVerifier CreateVerifier(StubHandler handler, string? secret = "secret-key") =>
        new(new HttpClient(handler),
            Options.Create(new RegistrationProtectionOptions { TurnstileSiteKey = "site-key", TurnstileSecretKey = secret }),
            NullLogger<TurnstileVerifier>.Instance);

    [Fact]
    public async Task Accepts_Everything_Without_Calling_Cloudflare_When_Not_Configured()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("must not be called"));

        var passed = await CreateVerifier(handler, secret: null).VerifyAsync(null, "1.2.3.4", CancellationToken.None);

        passed.Should().BeTrue();
    }

    [Fact]
    public async Task Rejects_A_Missing_Token_When_Configured()
    {
        var handler = new StubHandler(_ => throw new InvalidOperationException("must not be called"));

        (await CreateVerifier(handler).VerifyAsync(null, "1.2.3.4", CancellationToken.None)).Should().BeFalse();
    }

    [Theory]
    [InlineData("""{"success":true}""", true)]
    [InlineData("""{"success":false,"error-codes":["invalid-input-response"]}""", false)]
    public async Task Follows_Cloudflares_Verdict(string responseJson, bool expected)
    {
        var handler = new StubHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, System.Text.Encoding.UTF8, "application/json"),
            });

        var passed = await CreateVerifier(handler).VerifyAsync("token-1", "1.2.3.4", CancellationToken.None);

        passed.Should().Be(expected);
        handler.LastRequestUri.Should().Be(TurnstileVerifier.SiteVerifyUrl);
        handler.LastRequestBody.Should().Contain("secret=secret-key").And.Contain("response=token-1").And.Contain("remoteip=1.2.3.4");
    }

    [Fact]
    public async Task Lets_People_Through_When_Cloudflare_Is_Unreachable()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("network down"));

        (await CreateVerifier(handler).VerifyAsync("token-1", "1.2.3.4", CancellationToken.None)).Should().BeTrue();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public Uri?    LastRequestUri  { get; private set; }
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastRequestUri  = request.RequestUri;
            LastRequestBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return respond(request);
        }
    }
}
