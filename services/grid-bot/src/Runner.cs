namespace Grid.Bot;

using System;
using System.Linq;
using System.Threading;
using System.Reflection;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

using Grid.Bot.Metrics;
using Grid.Bot.Observability;

using Web;
using Grpc;
using Utility;
using Extensions;

internal static class Runner
{
#if DEBUG
    private const string _debugMode = "WARNING: RUNNING IN DEBUG MODE, THIS CAN POTENTIALLY LEAK MORE INFORMATION " +
                                     "THAN NEEDED, PLEASE RUN THIS ON RELEASE FOR PRODUCTION SCENARIOS.";
#endif

    private static IServiceProvider _services;

    public static void Invoke(string[] args)
    {
        // This has to come before anything that creates a metric.
        GridBotMetrics.SetEnvironment(EnvironmentDataProvider.EnvironmentName);
        GridBotMetrics.InitializeSeries();

        InvokeAsync(args).Wait();

        Environment.Exit(0);
    }

    internal static void ReportError(Exception ex)
    {
        var backtraceUtility = _services?.GetService<IBacktraceUtility>();

        backtraceUtility?.UploadException(ex);
    }

    private static ServiceProvider InitializeServices()
    {
        var services = new ServiceCollection();

        services.AddAppConfiguration();
        services.AddGlobalLogger();
        services.AddUtilities();

        services.AddClientSettings();
        services.AddJobManager();
        services.AddRateLimiting();
        services.AddHttpClient();

        services.AddUnifiedCommands();

        services.AddDiscord();
        services.AddDiscordEventHandlers();

        services.AddGrpc();

        return services.BuildServiceProvider();
    }

    private static void LogStartupInfo(ILogger logger)
    {
        var informationalVersion = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
        var metadataAttributes = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>();

        var buildTimeStamp = DateTime.Parse(metadataAttributes.FirstOrDefault(a => a.Key == "BuildTimestamp")?.Value ?? "1/1/1970");
        var gitHash = metadataAttributes.FirstOrDefault(a => a.Key == "GitHash")?.Value ?? "Unknown";
        var gitBranch = metadataAttributes.FirstOrDefault(a => a.Key == "GitBranch")?.Value ?? "Unknown";

        logger.LogInformation(
            LogEventCatalog.ServiceStarting,
            "Starting Grid.Bot; version={version}, build_timestamp={build_timestamp}, git_hash={git_hash}, git_branch={git_branch}",
            informationalVersion,
            buildTimeStamp,
            gitHash,
            gitBranch);
    
        GridBotMetrics.Build.Info
            .WithLabels(informationalVersion, gitHash, gitBranch, buildTimeStamp.ToString("o"), LogExportExtensions.SessionId)
            .Set(1);
    }

    private static async Task InvokeAsync(IEnumerable<string> args)
    {

        if (args.Contains("--write-local-config"))
        {
            await LocalConfigSync.RunAsync(args.Contains("--dry-run"));

            return;
        }

        var services = InitializeServices();

        _services = services;

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Grid.Bot.Runner");

        services.UseLogExport();
        LogStartupInfo(logger);

        services.UseTracing();

        UnifiedCommands.Public.Render.InitializeSeries();
#if DEBUG
        logger.LogWarning(_debugMode);
#endif

        services.UploadAllLogFilesToBacktrace();

        // Resolve now so the job manager starts before the bot connects.
        services.GetRequiredService<Commands.IJobManager>();

        services.UseGrpcServer(args);
        services.UseWebServer(args);
        services.UseMetricsServer();

        await services.UseDiscordAsync().ConfigureAwait(false);

        await Task.Delay(Timeout.Infinite).ConfigureAwait(false);
    }
}
