namespace Grid.Bot.Extensions;

using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;

using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;

using Grid.Bot.Observability;

/// <summary>
/// Extension methods for exporting logs over OTLP.
/// </summary>
public static class LogExportExtensions
{
    private sealed class RedactionProcessor : BaseProcessor<LogRecord>
    {
        public override void OnEnd(LogRecord data)
        {
            if (data.FormattedMessage is not null)
                data.FormattedMessage = LogRedaction.RedactText(data.FormattedMessage);

            if (data.Body is string body)
                data.Body = LogRedaction.RedactText(body);

            if (data.Attributes is not null)
            {
                data.Attributes = data.Attributes
                    .Select(attribute => new KeyValuePair<string, object>(
                        attribute.Key,
                        LogRedaction.RedactValue(attribute.Key, attribute.Value)))
                    .ToArray();
            }

            if (data.Exception is not null)
            {
                var exceptionType = data.Exception.GetType().FullName;
                data.Exception = null;
                data.Attributes ??= [];
                data.Attributes = [.. data.Attributes, new KeyValuePair<string, object>("exception.type", exceptionType)];
            }
        }
    }

    private sealed class ContextProcessor : BaseProcessor<LogRecord>
    {
        public override void OnEnd(LogRecord data)
        {
            var attributes = data.Attributes is null
                ? new List<KeyValuePair<string, object>>()
                : [.. data.Attributes];
            var context = new Dictionary<string, object>();
            LogContext.Enrich(context, data.CategoryName ?? "unknown");

            foreach (var attribute in context)
            {
                if (attributes.All(existing => existing.Key != attribute.Key))
                    attributes.Add(new(attribute.Key, attribute.Value));
            }

            data.Attributes = attributes;
        }
    }

    private sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
        where T : class
    {
        private sealed class NoopDisposable : IDisposable
        {
            public void Dispose()
            {
            }
        }

        public T CurrentValue { get; } = value;

        public T Get(string name) => CurrentValue;

        public IDisposable OnChange(Action<T, string> listener)
            => new NoopDisposable();
    }

    private static OpenTelemetryLoggerProvider _provider;

    /// <summary>
    /// Gets the ID unique to this run of the app, attached to every exported log record as <c>session.id</c>.
    /// </summary>
    public static string SessionId { get; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Starts exporting logs when <see cref="TelemetryOptions.LoggingEnabled"/> is set.
    /// </summary>
    /// <remarks>
    /// Every log line written through the application M.E.L. pipeline is exported with its trace and span
    /// context so that logs can be matched to their trace.
    /// </remarks>
    /// <param name="services">The <see cref="IServiceProvider"/>.</param>
    /// <exception cref="InvalidOperationException">Thrown if the logger factory is not of the expected type.</exception>
    public static void UseLogExport(this IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptionsMonitor<TelemetryOptions>>().CurrentValue;
        var logger = services
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger("Grid.Bot.LogExport");

        if (!options.LoggingEnabled)
        {
            logger.LogInformation(LogEventCatalog.LogExportDisabled, "Log export is disabled");

            return;
        }

        var version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        var loggerFactory = services.GetRequiredService<ILoggerFactory>();
        if (loggerFactory is not LoggerFactory concreteLoggerFactory)
            throw new InvalidOperationException("The application logger factory must be Microsoft.Extensions.Logging.LoggerFactory.");

        var loggerOptions = CreateLoggerOptions(options, version);

        _provider = new OpenTelemetryLoggerProvider(
            new StaticOptionsMonitor<OpenTelemetryLoggerOptions>(loggerOptions));
        concreteLoggerFactory.AddProvider(_provider);

        // The process exits without unwinding, so flush any pending logs on the way out.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            _provider?.Dispose();
        };

        logger.LogInformation(
            LogEventCatalog.LogExportEnabled,
            "Log export is enabled; endpoint={endpoint}, protocol={protocol}, minimum_level={minimum_level}, session_id={session_id}",
            options.LoggingOtlpEndpoint,
            options.LoggingOtlpProtocol,
            options.LoggingMinimumLevel,
            SessionId
        );
    }

    /// <summary>
    /// Creates the OpenTelemetry logger options used by the application.
    /// </summary>
    /// <param name="options">The telemetry options.</param>
    /// <param name="version">The application version.</param>
    /// <param name="configureExporter">Whether to configure the OTLP exporter.</param>
    /// <returns>The configured logger options.</returns>
    internal static OpenTelemetryLoggerOptions CreateLoggerOptions(
        TelemetryOptions options,
        string version,
        bool configureExporter = true)
    {
        ArgumentNullException.ThrowIfNull(options);

        var loggerOptions = new OpenTelemetryLoggerOptions
        {
            IncludeFormattedMessage = true,
            IncludeScopes = true,
            ParseStateValues = true
        };

        loggerOptions.SetResourceBuilder(ResourceBuilder.CreateDefault()
            .AddService(
                serviceName: options.LoggingServiceName,
                serviceVersion: version,
                serviceInstanceId: Environment.MachineName
            )
            .AddAttributes([
                new("deployment.environment.name", EnvironmentDataProvider.EnvironmentName),
                new("session.id", SessionId),
            ]));

        loggerOptions.AddProcessor(new ContextProcessor());

        if (configureExporter)
        {
            loggerOptions.AddProcessor(new RedactionProcessor());
            loggerOptions.AddOtlpExporter((exporter, processor) =>
            {
                exporter.Endpoint = new Uri(options.LoggingOtlpEndpoint);
                exporter.Protocol = options.LoggingOtlpProtocol == TracingOtlpProtocol.HttpProtobuf
                    ? OtlpExportProtocol.HttpProtobuf
                    : OtlpExportProtocol.Grpc;
                exporter.TimeoutMilliseconds = options.LoggingOtlpRequestTimeoutMilliseconds;

                processor.BatchExportProcessorOptions.MaxQueueSize = options.LoggingOtlpMaxQueueSize;
                processor.BatchExportProcessorOptions.MaxExportBatchSize = options.LoggingOtlpMaxExportBatchSize;
                processor.BatchExportProcessorOptions.ScheduledDelayMilliseconds = options.LoggingOtlpScheduledDelayMilliseconds;
                processor.BatchExportProcessorOptions.ExporterTimeoutMilliseconds = options.LoggingOtlpExporterTimeoutMilliseconds;

                if (!string.IsNullOrWhiteSpace(options.LoggingOtlpHeaders))
                    exporter.Headers = options.LoggingOtlpHeaders;
            });
        }

        return loggerOptions;
    }
}
