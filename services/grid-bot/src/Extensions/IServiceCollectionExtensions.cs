namespace Grid.Bot.Extensions;

using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.InteropServices;

using Discord;
using Discord.Rest;
using Discord.Commands;
using Discord.WebSocket;
using Discord.Interactions;

using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using MILogger = Microsoft.Extensions.Logging.ILogger;
using MILoggerFactory = Microsoft.Extensions.Logging.ILoggerFactory;
using MILoggerProvider = Microsoft.Extensions.Logging.ILoggerProvider;
using MsLogLevel = Microsoft.Extensions.Logging.LogLevel;

using Logging;

using Events;
using Utility;
using Commands;
using ClientSettings;
using UnifiedCommands.Public;

using Grid.JobManagement;
using Grid.PortManagement;
using Grid.ProcessManagement;

using EnvironmentProvider = Grid.Bot.EnvironmentDataProvider;

/// <summary>
/// Extension methods for <see cref="IServiceCollection"/>.
/// </summary>
public static class IServiceCollectionExtensions
{
    private static LogLevel ToLegacyLogLevel(MsLogLevel level)
        => level switch
        {
            MsLogLevel.Critical or MsLogLevel.Error => LogLevel.Error,
            MsLogLevel.Warning => LogLevel.Warning,
            MsLogLevel.Information => LogLevel.Information,
            MsLogLevel.Debug => LogLevel.Debug,
            MsLogLevel.Trace => LogLevel.Verbose,
            _ => LogLevel.None
        };

    /// <summary>
    /// Add the unified command service to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddUnifiedCommands(this IServiceCollection services)
        => services
            .AddSingleton<Support>()
            .AddSingleton<Render>()
            .AddSingleton<ExecuteScript>();

    /// <summary>
    /// Add all utilities to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddUtilities(this IServiceCollection services)
    {
        services.AddSingleton<IBacktraceUtility, BacktraceUtility>()
            .AddSingleton<IAdminUtility, AdminUtility>()
            .AddSingleton<IDiscordWebhookAlertManager, DiscordWebhookAlertManager>()
            .AddSingleton<IPerUserContextLoggerFactory, PerUserContextLoggerFactory>()
            .AddSingleton<IGridServerFileHelper, GridServerFileHelper>()
            .AddSingleton<IVaultFactory, VaultFactory>();

        return services;
    }

    /// <summary>
    /// Add the global logger to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddGlobalLogger(this IServiceCollection services)
    {
        services.AddSingleton<ILogger>(provider =>
        {
            var globalOptions = provider
                .GetRequiredService<IOptionsMonitor<GlobalOptions>>();

            return new Logger(
                name: globalOptions.CurrentValue.DefaultLoggerName,
                logLevelGetter: () => ToLegacyLogLevel(globalOptions.CurrentValue.DefaultLoggerLevel),
                logToConsole: globalOptions.CurrentValue.DefaultLoggerLogToConsole
            );
        })
        .AddLogging(builder =>
        {
            builder.Services.AddSingleton<MILoggerProvider>(provider =>
                new MicrosoftLoggerProvider(provider.GetRequiredService<ILogger>()));
        })
        .AddSingleton<MILogger>(provider =>
            provider.GetRequiredService<MILoggerFactory>().CreateLogger(nameof(IServiceCollectionExtensions)));

        return services;
    }

    /// <summary>
    /// Adds the job manager to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddJobManager(this IServiceCollection services)
    {
        services.AddSingleton<IJobManagerGridServer>(provider =>
        {
            var clientSettingsClient = new ClientSettingsFactoryProxyClient(provider.GetRequiredService<IClientSettingsFactory>());

            var jobManagerFactory = new JobManagerGridServerFactory();

            var jobManagerGridServer = jobManagerFactory.GetJobManager(
                provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<JobManagerGridServerFactory>>(),
                provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<PortAllocator>>(),
                clientSettingsClient,
                provider.GetRequiredService<GridServerSettings>()
            );

            jobManagerGridServer.Start();

            return jobManagerGridServer;
        });

#if DEBUG
        services.AddSingleton<IJobManager>(provider =>
            provider.GetRequiredService<IOptionsMonitor<GridOptions>>().CurrentValue.DebugUseNoopJobManager
                ? new NoopJobManager()
                : ActivatorUtilities.CreateInstance<JobManager>(provider));
#else
        services.AddSingleton<IJobManager, JobManager>();
#endif

        return services;
    }

    /// <summary>
    /// Adds the in-memory rate limiters to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddRateLimiting(this IServiceCollection services)
        => services.AddSingleton<IRateLimiterRegistry, RateLimiterRegistry>();

    /// <summary>
    /// Adds all client settings related components to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddClientSettings(this IServiceCollection services)
    {
        services.AddSingleton<IClientSettingsFactory>(provider =>
        {
            var clientSettingsOptions = provider.GetRequiredService<IOptionsMonitor<ClientSettingsOptions>>();
            var clientSettingsSettings = clientSettingsOptions.CurrentValue;
            var globalOptions = provider.GetRequiredService<IOptionsMonitor<GlobalOptions>>().CurrentValue;

            var vaultClient = clientSettingsSettings.ClientSettingsViaVault
                ? provider.GetRequiredService<IVaultFactory>().CreateClient(
                    clientSettingsSettings.ClientSettingsVaultAddress ?? globalOptions.VaultAddress,
                    clientSettingsSettings.ClientSettingsVaultToken ?? globalOptions.VaultCredential)
                : null;

            return new ClientSettingsFactory(
                vaultClient,
                clientSettingsOptions,
                provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ClientSettingsFactory>>()
            );
        });

        return services;
    }

    /// <summary>
    /// Adds all Discord related components to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddDiscord(this IServiceCollection services)
    {
        var socketConfig = new DiscordSocketConfig()
        {
            GatewayIntents =
                GatewayIntents.GuildMessages
                | GatewayIntents.DirectMessages
                | GatewayIntents.Guilds
                | GatewayIntents.MessageContent,
            ConnectionTimeout = int.MaxValue, // Temp until discord-net/Discord.Net#2743 is fixed
#if DEBUG || DEBUG_LOGGING_IN_PROD
            LogLevel = LogSeverity.Debug,
#else
            LogGatewayIntentWarnings = false,
            SuppressUnknownDispatchWarnings = true,
#endif
        };

        var interactionServiceConfig = new InteractionServiceConfig()
        {
            LogLevel = LogSeverity.Debug,
            ThrowOnError = false
        };

        var commandServiceConfig = new CommandServiceConfig()
        {
            LogLevel = LogSeverity.Debug,
            CaseSensitiveCommands = false,
            IgnoreExtraArgs = true,
            ThrowOnError = false
        };

        services.AddSingleton(socketConfig)
            .AddSingleton(interactionServiceConfig)
            .AddSingleton(commandServiceConfig)
            .AddSingleton<IRestClientProvider>(x => x.GetRequiredService<DiscordShardedClient>())
            .AddSingleton<DiscordShardedClient>()
            .AddSingleton<InteractionService>()
            .AddSingleton<CommandService>();

        return services;
    }

    /// <summary>
    /// Adds all Discord event handlers to the service collection.
    /// </summary>
    /// <param name="services">The <see cref="IServiceCollection"/>.</param>
    /// <returns>The <see cref="IServiceCollection"/>.</returns>
    public static IServiceCollection AddDiscordEventHandlers(this IServiceCollection services)
    {
        // Event Handlers
        services.AddSingleton<OnLogMessage>()
            .AddSingleton<OnMessage>()
            .AddSingleton<OnInteraction>()
            .AddSingleton<OnInteractionExecuted>()
            .AddSingleton<OnShardReady>()
            .AddSingleton<OnCommandExecuted>();

        return services;
    }
}
