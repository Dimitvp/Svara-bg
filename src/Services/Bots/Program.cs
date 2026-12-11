using Serilog;
using Svara.Bots;
using Svara.Bots.Admin;
using Svara.Bots.Auth;
using Svara.Bots.Game;
using Svara.Shared.Domain.Services;
using Svara.Shared.Infrastructure.Logging;

var builder = Host.CreateApplicationBuilder(args);

Log.Logger = SvaraLoggingConfiguration.Build(builder.Environment, "Bots").CreateLogger();
builder.Services.AddSerilog();

// Fail fast on a half-configured deployment: enabled bots need every URL and secret.
builder.Services.AddOptions<BotOptions>()
    .Bind(builder.Configuration.GetSection(BotOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddSingleton<BotAuthenticator>();
builder.Services.AddHttpClient<BotTokenClient>();
builder.Services.AddHttpClient<GameLobbyClient>();
builder.Services.AddHttpClient<BotRefillClient>();
builder.Services.AddHttpClient<AdminSyncClient>();
builder.Services.AddSingleton<IHandScorer, HandScorer>();
builder.Services.AddHostedService<BotsWorker>();

// Leaving the table on shutdown returns the bots' chips; give it time before SIGKILL.
builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(15));

builder.Build().Run();
