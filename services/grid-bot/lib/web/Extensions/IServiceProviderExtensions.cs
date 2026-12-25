namespace Grid.Bot.Web;

using System;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Server.Kestrel.Core;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;

using Prometheus;

using Utility;
using ClientSettings;

using Routes;
using Middleware;
using Extensions;
using Grid.Bot.Observability;
using Grid.Bot;

/// <summary>
/// gRPC extensions for the <see cref="IServiceProvider"/>
/// </summary>
public static class IServiceProviderExtensions
{
    /// <summary>
    /// Implement the grid-service WebSrv server into the current service provider.
    /// </summary>
    /// <param name="services">The <see cref="IServiceProvider"/></param>
    /// <param name="args">The application arguments.</param>
    public static void UseWebServer(this IServiceProvider services, IEnumerable<string> args)
    {
        var webOptions = services.GetRequiredService<IOptionsMonitor<WebOptions>>();
        var webSettings = webOptions.CurrentValue;
        var logger = services
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Grid.Bot.Web");

        if (!webSettings.IsWebServerEnabled)
        {
            logger.LogWarning("The grid-bot web server is disabled in settings, not starting web server");

            return;
        }

        var clientSettingsFactory = services.GetRequiredService<IClientSettingsFactory>();

        logger.LogInformation(
            "Starting web server; endpoint={endpoint}",
            webSettings.WebServerBindAddress);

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

        var avatarOptions = services.GetRequiredService<IOptionsMonitor<AvatarOptions>>();
        var clientSettingsOptions = services.GetRequiredService<IOptionsMonitor<ClientSettingsOptions>>();

        builder.Services.AddSingleton(clientSettingsFactory);
        builder.Services.AddSingleton(clientSettingsOptions);
        builder.Services.AddSingleton(avatarOptions);

        builder.Services.AddHttpClient();

        // Routes
        builder.Services.AddSingleton<Avatar>();
        builder.Services.AddSingleton<ClientSettings>();
        builder.Services.AddSingleton<VersionCompatibility>();

        builder.Services.AddRouting();
        
        // Conmfigure case insensitive routing
        builder.Services.Configure<RouteOptions>(options =>
        {
            options.LowercaseQueryStrings = true;
            options.LowercaseUrls = true;
        });

        builder.Services.AddHealthChecks();
        builder.Services.AddMetrics();

        if (webSettings.WebServerUseTls)
        {
            builder.Services.Configure<KestrelServerOptions>(options =>
            {
                options.ConfigureEndpointDefaults(listenOptions =>
                {
                    try
                    {
                        listenOptions.UseHttps(webSettings.WebServerCertificatePath, webSettings.WebServerCertificatePassword);
                        listenOptions.Protocols = HttpProtocols.Http1AndHttp2;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(
                            ex,
                            "Failed to load TLS certificate; outcome=fallback");
                    }
                });
            });
        }

        if (webSettings.IsWebServerBehindProxy)
        {
            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownNetworks.Clear();
                options.KnownProxies.Clear();

                foreach (var ip in webSettings.WebServerAllowedProxyRanges)
                    options.KnownNetworks.Add(IPNetwork.Parse(ip));
            });
        }

        var app = builder.Build();

        app.UseMiddleware<HttpServerRequestLoggingMiddleware>();
        app.UseMiddleware<UnhandledExceptionMiddleware>();

        app.UseRouting();
        
        app.UseHealthChecks("/health");

        app.UseTelemetry();

        if (webSettings.IsWebServerBehindProxy)
            app.UseForwardedHeaders();

        app.MapFallback(async context =>
        {
            context.Response.StatusCode = 404;

            await context.Response.WriteRbxError(string.Empty);
        });

        var avatar = app.Services.GetRequiredService<Avatar>();
        var clientSettings = app.Services.GetRequiredService<ClientSettings>();
        var versionCompatibility = app.Services.GetRequiredService<VersionCompatibility>();

        // Avatar routes
        app.MapGet("/v1/avatar-fetch", avatar.GetAvatarFetch);

        // Client settings routes
        app.MapGet("/v1/settings/application", clientSettings.GetApplicationSettings);

        // Version compatibility routes
        app.MapGet("/GetAllowedMd5Hashes", versionCompatibility.GetAllowedMd5Hashes);

        // Start the web server
        Task.Factory.StartNew(() => app.Run(webSettings.WebServerBindAddress), TaskCreationOptions.LongRunning);
    }
}
