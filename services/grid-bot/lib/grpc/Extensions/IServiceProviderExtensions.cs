namespace Grid.Bot.Grpc;

using System;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Authentication;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Server.Kestrel.Core;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;

using Discord.WebSocket;

using Utility;
using Grid.Logging;
using Grid.Bot;

using StructuredLogger = Microsoft.Extensions.Logging.ILogger<GridBotGrpcServer>;
using StructuredEventId = Microsoft.Extensions.Logging.EventId;

/// <summary>
/// gRPC extensions for the <see cref="IServiceProvider"/>
/// </summary>
public static class IServiceProviderExtensions
{
    internal const int GrpcServerStartingEventId = 1500;
    internal const int GrpcServerStartedEventId = 1501;
    internal const int GrpcServerTlsConfiguredEventId = 1502;
    internal const int GrpcServerTlsFallbackEventId = 1503;
    internal const int GrpcServerFailedEventId = 1504;

    /// <summary>
    /// Implement the grid-bot gRPC server into the current service provider.
    /// </summary>
    /// <param name="services">The <see cref="IServiceProvider"/></param>
    /// <param name="args">The application arguments.</param>
    public static void UseGrpcServer(this IServiceProvider services, IEnumerable<string> args)
    {
        var grpcOptions = services.GetRequiredService<IOptionsMonitor<GrpcOptions>>();
        var grpcSettings = grpcOptions.CurrentValue;
        var logger = services
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Grid.Bot.Grpc");

        if (!grpcSettings.GridBotGrpcServerEnabled)
        {
            logger.LogWarning("The grid-bot gRPC server is disabled in settings, not starting gRPC server");

            return;
        }

        var maintenanceOptions = services.GetRequiredService<IOptionsMonitor<MaintenanceOptions>>();
        var settingsWriter = services.GetRequiredService<ISettingsWriter>();
        var discordOptions = services.GetRequiredService<IOptionsMonitor<DiscordOptions>>();

        var client = services.GetRequiredService<DiscordShardedClient>();
        
        logger.LogInformation(
            "Starting gRPC server; endpoint={endpoint}",
            grpcSettings.GridBotGrpcServerEndpoint);

        var builder = WebApplication.CreateBuilder([.. args]);

        builder.Logging.ClearProviders();
        var globalOptions = services.GetService<IOptionsMonitor<GlobalOptions>>()?.CurrentValue;
        builder.Logging.Configure(options => options.ActivityTrackingOptions =
            ActivityTrackingOptions.TraceId
            | ActivityTrackingOptions.SpanId
            | ActivityTrackingOptions.ParentId
            | ActivityTrackingOptions.TraceState);

        if (globalOptions?.DefaultLoggerLogToConsole != false)
        {
            builder.Logging.AddJsonConsole(options =>
            {
                options.IncludeScopes = true;
                options.TimestampFormat = "O";
                options.UseUtcTimestamp = true;
                options.JsonWriterOptions = new JsonWriterOptions { Indented = false };
            });
            var consoleLevel = globalOptions?.DefaultLoggerConsoleLevel
                ?? globalOptions?.DefaultLoggerLevel
                ?? LogLevel.Information;
            builder.Logging.AddFilter<ConsoleLoggerProvider>(
                (_, level) => level >= consoleLevel);
        }

        if (globalOptions?.DefaultLoggerLogToFile == true)
        {
            builder.Logging.AddProvider(new JsonFileLoggerProvider(
                globalOptions.DefaultLoggerFileDirectory,
                globalOptions.DefaultLoggerFileName,
                globalOptions.DefaultLoggerFileMaxBytes,
                globalOptions.DefaultLoggerFileRetainedCount,
                globalOptions.DefaultLoggerFileCompressRotated,
                globalOptions.DefaultLoggerFileMaxDirectoryBytes));
            var fileLevel = globalOptions.DefaultLoggerFileLevel ?? globalOptions.DefaultLoggerLevel;
            builder.Logging.AddFilter<JsonFileLoggerProvider>(
                (_, level) => level >= fileLevel);
        }

        StructuredLogger structuredLogger = null;

        builder.Services.AddSingleton(client);
        builder.Services.AddSingleton(maintenanceOptions);
        builder.Services.AddSingleton(settingsWriter);
        builder.Services.AddSingleton(discordOptions);

        builder.Services.AddGrpc();

        if (grpcSettings.GrpcServerUseTls)
        {
            builder.Services.Configure<KestrelServerOptions>(options =>
            {
                options.ConfigureEndpointDefaults(listenOptions =>
                {
                    listenOptions.Protocols = HttpProtocols.Http2;

                    try
                    {
                        listenOptions.UseHttps(grpcSettings.GrpcServerCertificatePath, grpcSettings.GrpcServerCertificatePassword, httpsOptions =>
                        {
                            httpsOptions.SslProtocols = SslProtocols.Tls13 | SslProtocols.Tls12;
                        });

                        LogTlsConfigured(
                            structuredLogger,
                            grpcSettings.GridBotGrpcServerEndpoint,
                            tlsEnabled: true,
                            outcome: "enabled");
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(
                            ex,
                            "Failed to configure gRPC with HTTPS; endpoint={endpoint}, outcome=fallback",
                            grpcSettings.GridBotGrpcServerEndpoint);
                        LogTlsFallback(
                            structuredLogger,
                            grpcSettings.GridBotGrpcServerEndpoint,
                            ex);
                    }
                });
            });

            // set urls
        }
        else
        {
            builder.Services.Configure<KestrelServerOptions>(options =>
            {
                options.ConfigureEndpointDefaults(listenOptions =>
                {
                    listenOptions.Protocols = HttpProtocols.Http2;
                });
            });
        }

        var app = builder.Build();
        structuredLogger = app.Services.GetRequiredService<StructuredLogger>();

        if (!grpcSettings.GrpcServerUseTls)
            LogTlsConfigured(
                structuredLogger,
                grpcSettings.GridBotGrpcServerEndpoint,
                tlsEnabled: false,
                outcome: "disabled");

        LogServerStarting(
            structuredLogger,
            grpcSettings.GridBotGrpcServerEndpoint,
            grpcSettings.GrpcServerUseTls);

        app.MapGrpcService<GridBotGrpcServer>();

        app.Lifetime.ApplicationStarted.Register(() => LogServerStarted(
            structuredLogger,
            grpcSettings.GridBotGrpcServerEndpoint,
            grpcSettings.GrpcServerUseTls));

        Task.Factory.StartNew(() =>
        {
            try
            {
                app.Run(grpcSettings.GridBotGrpcServerEndpoint);
            }
            catch (Exception ex)
            {
                LogServerFailed(
                    structuredLogger,
                    grpcSettings.GridBotGrpcServerEndpoint,
                    grpcSettings.GrpcServerUseTls,
                    ex);

                throw;
            }
        }, TaskCreationOptions.LongRunning);
    }

    internal static void LogServerStarting(StructuredLogger logger, string endpoint, bool tlsEnabled)
        => logger.LogInformation(
            new StructuredEventId(GrpcServerStartingEventId, "GrpcServerStarting"),
            "gRPC server lifecycle event for {endpoint}; TLS enabled: {tls_enabled}; outcome: {outcome}",
            endpoint,
            tlsEnabled,
            "starting");

    internal static void LogServerStarted(StructuredLogger logger, string endpoint, bool tlsEnabled)
        => logger.LogInformation(
            new StructuredEventId(GrpcServerStartedEventId, "GrpcServerStarted"),
            "gRPC server lifecycle event for {endpoint}; TLS enabled: {tls_enabled}; outcome: {outcome}",
            endpoint,
            tlsEnabled,
            "started");

    internal static void LogTlsConfigured(StructuredLogger logger, string endpoint, bool tlsEnabled, string outcome)
        => logger.LogInformation(
            new StructuredEventId(GrpcServerTlsConfiguredEventId, "GrpcServerTlsConfigured"),
            "gRPC TLS configuration event for {endpoint}; TLS enabled: {tls_enabled}; outcome: {outcome}",
            endpoint,
            tlsEnabled,
            outcome);

    internal static void LogTlsFallback(StructuredLogger logger, string endpoint, Exception exception)
        => logger.LogError(
            new StructuredEventId(GrpcServerTlsFallbackEventId, "GrpcServerTlsFallback"),
            exception,
            "gRPC TLS configuration event for {endpoint}; TLS enabled: {tls_enabled}; outcome: {outcome}",
            endpoint,
            true,
            "fallback");

    internal static void LogServerFailed(StructuredLogger logger, string endpoint, bool tlsEnabled, Exception exception)
        => logger.LogError(
            new StructuredEventId(GrpcServerFailedEventId, "GrpcServerFailed"),
            exception,
            "gRPC server lifecycle event for {endpoint}; TLS enabled: {tls_enabled}; outcome: {outcome}",
            endpoint,
            tlsEnabled,
            "failure");
}
