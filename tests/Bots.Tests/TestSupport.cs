using System.Net;
using System.Text;
using Microsoft.Extensions.Options;

namespace Svara.Bots.Tests;

internal static class TestSupport
{
    public static IOptions<BotOptions> Options(Action<BotOptions>? configure = null)
    {
        var options = new BotOptions
        {
            Enabled       = true,
            IdentityUrl   = "http://identity:8080",
            GameUrl       = "http://game:8080",
            ClientSecret  = "client-secret",
            Password      = "bot-password",
            IdentityInternalKey = "identity-key",
            Tables        = [new BotTableOptions { Name = "Класика — 777 Цар", Accounts = ["Pesho"] }],
            LoginInterval = TimeSpan.FromSeconds(15),
        };
        configure?.Invoke(options);
        return Microsoft.Extensions.Options.Options.Create(options);
    }

    /// <summary>An unsigned JWT with the given subject — the bot only reads "sub".</summary>
    public static string Jwt(Guid subject)
    {
        static string Part(string json) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{Part("""{"alg":"none"}""")}.{Part($$"""{"sub":"{{subject}}","is_bot":"true"}""")}.";
    }

    public static HttpResponseMessage TokenResponse(Guid subject, int expiresIn = 900) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(
            $$"""{"access_token":"{{Jwt(subject)}}","token_type":"Bearer","expires_in":{{expiresIn}}}""",
            Encoding.UTF8, "application/json"),
    };
}

/// <summary>Answers each request with the next queued response and records what was sent.</summary>
internal sealed class ScriptedHandler(params Func<HttpResponseMessage>[] responses) : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _responses = new(responses);

    public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        Requests.Add((request, body));
        return _responses.Count > 0 ? _responses.Dequeue()() : new HttpResponseMessage(HttpStatusCode.InternalServerError);
    }
}
