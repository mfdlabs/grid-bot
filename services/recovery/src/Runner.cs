namespace Grid.Bot;

using System;
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;

using Discord;
using Discord.WebSocket;

using Grpc.Net.Client;

using V1;
using Grid.Bot.Observability;
using Events;
using Prometheus;

internal static class Runner
{
    private sealed class RunnerLoggingCategory { }

#if DEBUG
    private const string _debugMode = "WARNING: RUNNING IN DEBUG MODE, THIS CAN POTENTIALLY LEAK MORE INFORMATION " +
                                     "THAN NEEDED, PLEASE RUN THIS ON RELEASE FOR PRODUCTION SCENARIOS.";
#endif

    public static void Invoke(string[] args)
    {
        InvokeAsync(args).Wait();

        Environment.Exit(0);
    }

    private static ServiceProvider InitializeServices()
    {
        var services = new ServiceCollection();

        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var settings = configuration.Get<RecoveryOptions>() ?? new RecoveryOptions();

        services.AddSingleton<IValidateOptions<RecoveryOptions>, RecoveryOptionsValidator>();
        services.AddOptions<RecoveryOptions>()
            .Bind(configuration)
            .PostConfigure(o =>
            {
                // Backwards compat: a single comma separated value instead of an indexed list.
                var csv = configuration[nameof(RecoveryOptions.PreviousPhaseCommands)];

                if (!string.IsNullOrWhiteSpace(csv))
                    o.PreviousPhaseCommands = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            });

        services.AddLogging(builder =>
        {
            builder
                .SetMinimumLevel(LogLevel.Trace)
                .Configure(options => options.ActivityTrackingOptions =
                    ActivityTrackingOptions.TraceId
                    | ActivityTrackingOptions.SpanId
                    | ActivityTrackingOptions.ParentId
                    | ActivityTrackingOptions.TraceState);

            if (settings.DefaultLoggerLogToConsole)
            {
                builder.AddJsonConsole(options =>
                {
                    options.IncludeScopes = true;
                    options.TimestampFormat = "O";
                    options.UseUtcTimestamp = true;
                    options.JsonWriterOptions = new JsonWriterOptions { Indented = false };
                });
                var consoleLevel = settings.DefaultLoggerConsoleLevel ?? settings.DefaultLoggerLevel;
                builder.AddFilter<ConsoleLoggerProvider>(
                    (_, level) => level >= consoleLevel);
            }

            if (settings.DefaultLoggerLogToFile)
            {
                builder.AddProvider(new JsonFileLoggerProvider(
                    settings.DefaultLoggerFileDirectory,
                    settings.DefaultLoggerFileName,
                    settings.DefaultLoggerFileMaxBytes,
                    settings.DefaultLoggerFileRetainedCount,
                    settings.DefaultLoggerFileCompressRotated,
                    settings.DefaultLoggerFileMaxDirectoryBytes));
                var fileLevel = settings.DefaultLoggerFileLevel ?? settings.DefaultLoggerLevel;
                builder.AddFilter<JsonFileLoggerProvider>(
                    (_, level) => level >= fileLevel);
            }
        });

        var informationalVersion = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;

        var config = new DiscordSocketConfig()
        {
            GatewayIntents =
                GatewayIntents.GuildMessages
                | GatewayIntents.DirectMessages
                | GatewayIntents.MessageContent,
            ConnectionTimeout = int.MaxValue, // Temp until discord-net/Discord.Net#2743 is fixed
            LogLevel = LogSeverity.Debug,
        };

        services.AddSingleton(config).AddSingleton<DiscordShardedClient>();

        // Event Handlers
        services.AddSingleton<OnLogMessage>()
            .AddSingleton<OnMessage>()
            .AddSingleton<OnInteraction>()
            .AddSingleton<OnShardReady>()
            .AddSingleton<IBotManager, BotManager>()
            .AddSingleton<IDiscordWebhookAlertManager, DiscordWebhookAlertManager>();

        // Http Client Factory
        services.AddHttpClient();

        services.AddSingleton(serviceProvider => GetGridBotClient(
            settings,
            serviceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<RunnerLoggingCategory>>()));
        services.AddSingleton<BotCheckWorker>();

        return services.BuildServiceProvider();
    }

    private static GridBotAPI.GridBotAPIClient GetGridBotClient(RecoveryOptions settings, Microsoft.Extensions.Logging.ILogger logger)
    {
        if (settings.StandaloneMode)
        {
            RecoveryLog.GrpcClientConfigured(logger, "standalone", false, "standalone");
            return null;
        }

        GrpcChannel channel;

        if (settings.GridBotEndpoint.StartsWith("https"))
        {
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
            };

            var httpClient = new HttpClient(handler);
            channel = GrpcChannel.ForAddress(settings.GridBotEndpoint, new GrpcChannelOptions { HttpClient = httpClient });
        }
        else
        {
            channel = GrpcChannel.ForAddress(settings.GridBotEndpoint);

            System.AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
        }

        RecoveryLog.GrpcClientConfigured(
            logger,
            settings.GridBotEndpoint,
            settings.GridBotEndpoint.StartsWith("https"),
            "configured");
        return new GridBotAPI.GridBotAPIClient(channel);
    }

    private static RecoveryOptions GetValidatedOptions(
        IServiceProvider services,
        Microsoft.Extensions.Logging.ILogger typedLogger)
    {
        try
        {
            return services.GetRequiredService<IOptions<RecoveryOptions>>().Value;
        }
        catch (OptionsValidationException e)
        {
            foreach (var failure in e.Failures)
            {
                RecoveryLog.ConfigurationInvalid(typedLogger, failure);
            }

            Environment.Exit(1);
            throw;
        }
    }

    private static async Task InvokeAsync(IEnumerable<string> args)
    {
        var services = InitializeServices();
        var typedLogger = services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<RunnerLoggingCategory>>();
        var settings = GetValidatedOptions(services, typedLogger);
        typedLogger.LogInformation(
            "Recovery service starting; version={version}; logger={logger_name}",
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown",
            settings.DefaultLoggerName);
        RecoveryLog.RunnerStartup(
            typedLogger,
            settings.StandaloneMode ? "standalone" : "monitored",
            Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown");

#if DEBUG
        typedLogger.LogWarning(_debugMode);
#endif

        try
        {
            new KestrelMetricServer(
                port: settings.MetricsServerPort
            ).Start();
        }
        catch (Exception e)
        {
            RecoveryLog.MetricsServerFailed(typedLogger, settings.MetricsServerPort, e);
        }

        if (settings.StandaloneMode)
        {
            var botManager = services.GetRequiredService<IBotManager>();
            await botManager.StartAsync().ConfigureAwait(false);

            await Task.Delay(Timeout.Infinite).ConfigureAwait(false);

            return;
        }

        var botCheckWorker = services.GetRequiredService<BotCheckWorker>();

        await botCheckWorker.StartAsync().ConfigureAwait(false);

        await Task.Delay(Timeout.Infinite).ConfigureAwait(false);
    }
}
