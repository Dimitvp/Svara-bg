using System.Diagnostics;

namespace Svara.Frontend.E2E.Support;

/// <summary>
/// Stops, kills and starts the local Docker stack's Game service, for the shutdown and crash
/// scenarios. Needs the docker CLI on PATH. E2E_GAME_CONTAINER overrides the container name.
/// </summary>
public static class GameContainer
{
    private static readonly string Name = Environment.GetEnvironmentVariable("E2E_GAME_CONTAINER") ?? "svara-game";

    /// <summary>SIGTERM, then as long as the container's stop_grace_period allows (30 s) — a graceful shutdown.</summary>
    public static Task StopAsync() => DockerAsync("stop", Name);

    /// <summary>SIGKILL — the process gets no chance to clean up, like a crash or a power loss.</summary>
    public static Task KillAsync() => DockerAsync("kill", Name);

    /// <summary>Starts the container and waits until Game answers its health endpoint.</summary>
    public static async Task StartAsync()
    {
        await DockerAsync("start", Name);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var deadline = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if ((await http.GetAsync(HealthUrl)).IsSuccessStatusCode) return;
            }
            catch (Exception) { /* not listening yet */ }
            await Task.Delay(1000);
        }
        Assert.Fail($"{Name} did not answer {HealthUrl} within 90 s of starting");
    }

    private static string HealthUrl => $"{PlaywrightSettings.GameUrl}/health";

    private static async Task<string> DockerAsync(params string[] arguments)
    {
        var info = new ProcessStartInfo("docker") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        var error  = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            Assert.Fail($"docker {string.Join(' ', arguments)} failed ({process.ExitCode}): {error.Trim()}");
        return output.Trim();
    }
}
