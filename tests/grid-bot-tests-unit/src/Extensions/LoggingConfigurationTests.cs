namespace Grid.Bot.Tests.Unit.Extensions;

using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Text.Json;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;

using OpenTelemetry;
using OpenTelemetry.Logs;

using Xunit;

using Grid.Bot;
using Grid.Bot.Extensions;
using Grid.Bot.Observability;

/// <summary>
/// Tests the native logging and OTLP configuration.
/// </summary>
public sealed class LoggingConfigurationTests
{

    private sealed class CapturingProcessor(List<LogRecord> records) : BaseProcessor<LogRecord>
    {
        public override void OnEnd(LogRecord data) => records.Add(data);
    }

    private sealed class TestOptionsMonitor<T>(T value) : IOptionsMonitor<T>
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

        public IDisposable OnChange(Action<T, string> listener) => new NoopDisposable();
    }

    /// <summary>
    /// Verifies application logs are emitted as structured JSON with activity fields.
    /// </summary>
    [Fact]
    public void AddGlobalLogger_WritesStructuredJson()
    {
        var originalOutput = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);

        try
        {
            var services = new ServiceCollection();
            services.AddGlobalLogger();

            using var provider = services.BuildServiceProvider();
            using var activity = new Activity("json-log")
                .SetIdFormat(ActivityIdFormat.W3C)
                .Start();

            provider.GetRequiredService<ILogger<LoggingConfigurationTests>>()
                .LogInformation("Processed {item_count} items", 3);
        }
        finally
        {
            Console.SetOut(originalOutput);
        }

        using var document = JsonDocument.Parse(output.ToString());
        var root = document.RootElement;

        Assert.Equal("Processed 3 items", root.GetProperty("Message").GetString());
        Assert.Equal(3, root.GetProperty("State").GetProperty("item_count").GetInt32());
        Assert.Contains("TraceId", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("SpanId", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies OTLP records retain structured state, scopes, and trace correlation.
    /// </summary>
    [Fact]
    public void CreateLoggerOptions_PreservesStructuredStateAndTraceCorrelation()
    {
        var options = LogExportExtensions.CreateLoggerOptions(
            new TelemetryOptions
            {
                LoggingServiceName = "test-service",
                LoggingOtlpEndpoint = "http://localhost:4317"
            },
            "test-version",
            configureExporter: false);

        var records = new List<LogRecord>();
        options.AddProcessor(new CapturingProcessor(records));

        using var provider = new OpenTelemetryLoggerProvider(new TestOptionsMonitor<OpenTelemetryLoggerOptions>(options));
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        using var activity = new Activity("otlp-log")
            .SetIdFormat(ActivityIdFormat.W3C)
            .Start();

        var logger = factory.CreateLogger("tests");
        using (logger.BeginScope(new Dictionary<string, object>
        {
            ["request.id"] = "request-1"
        }))
        {
            logger.LogInformation("Processed {item_count} items", 3);
        }

        var record = Assert.Single(records);
        Assert.Equal(activity.TraceId, record.TraceId);
        Assert.Equal(activity.SpanId, record.SpanId);
        Assert.Equal("Processed 3 items", record.FormattedMessage);
        Assert.Equal(3, record.Attributes.Single(attribute => attribute.Key == "item_count").Value);
        Assert.Equal("tests", record.Attributes.Single(attribute => attribute.Key == "component").Value);
        Assert.Contains(record.Attributes, attribute => attribute.Key == "host.name");
        Assert.Contains(record.Attributes, attribute => attribute.Key == "process.pid");
        Assert.True(options.IncludeScopes);
    }

    /// <summary>
    /// Verifies console output can be disabled while JSON file output remains available.
    /// </summary>
    [Fact]
    public void AddGlobalLogger_CanDisableConsoleAndEnableFileOutput()
    {
        var directory = Path.Combine(Path.GetTempPath(), "grid-bot-logging-tests", Guid.NewGuid().ToString("N"));
        var fileName = "service.log";
        var originalOutput = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);

        try
        {
            var services = new ServiceCollection();
            services.AddOptions<GlobalOptions>().Configure(options =>
            {
                options.DefaultLoggerLogToConsole = false;
                options.DefaultLoggerLogToFile = true;
                options.DefaultLoggerLevel = LogLevel.Trace;
                options.DefaultLoggerFileLevel = LogLevel.Error;
                options.DefaultLoggerFileDirectory = directory;
                options.DefaultLoggerFileName = fileName;
            });
            services.AddGlobalLogger();

            using (var provider = services.BuildServiceProvider())
            {
                var logger = provider.GetRequiredService<ILogger<LoggingConfigurationTests>>();
                logger.LogInformation("Filtered {item_count}", 1);
                logger.LogError("File-only {item_count}", 1);
            }

            var path = JsonFileLoggerProvider.GetPath(directory, fileName);
            Assert.True(File.Exists(path));
            Assert.Contains("File-only 1", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.DoesNotContain("Filtered 1", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.Empty(output.ToString());
        }
        finally
        {
            Console.SetOut(originalOutput);

            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Verifies the file provider rotates, compresses, and retains bounded log files.
    /// </summary>
    [Fact]
    public void JsonFileLoggerProvider_RotatesAndRetainsFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "grid-bot-logging-tests", Guid.NewGuid().ToString("N"));

        try
        {
            using (var provider = new JsonFileLoggerProvider(
                directory,
                "service.log",
                maxFileSizeBytes: 256,
                retainedFileCount: 2,
                compressRotatedFiles: true,
                maxDirectorySizeBytes: 1024))
            {
                var logger = provider.CreateLogger("tests");
                for (var index = 0; index < 8; index++)
                    logger.LogInformation("Rotation record {index} {payload}", index, new string('x', 100));
            }

            Assert.True(File.Exists(Path.Combine(directory, "service.log")));
            Assert.True(File.Exists(Path.Combine(directory, "service.log.1.gz")));
            Assert.True(File.Exists(Path.Combine(directory, "service.log.2.gz")));
            Assert.False(File.Exists(Path.Combine(directory, "service.log.3.gz")));
            Assert.InRange(
                Directory.EnumerateFiles(directory, "service.log*").Sum(path => new FileInfo(path).Length),
                0,
                1024);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// Verifies common credentials are removed from exported diagnostic values.
    /// </summary>
    [Fact]
    public void LogRedaction_RemovesCredentialsAndPreservesStructuredValues()
    {
        Assert.Equal("[REDACTED]", LogRedaction.RedactValue("access_token", "secret"));
        Assert.Equal(
            "request https://[REDACTED]@example.test/?token=[REDACTED]",
            LogRedaction.RedactText("request https://user:password@example.test/?token=secret"));
        Assert.Equal(3, LogRedaction.RedactValue("item_count", 3));
    }

    /// <summary>
    /// Verifies the OTLP HTTP exporter sends a payload to a reachable receiver.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    [Fact]
    public async Task CreateLoggerOptions_ExportsOverHttpProtobuf()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        var requestReceived = new TaskCompletionSource<byte[]>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var receiver = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var stream = client.GetStream();
            using var request = new MemoryStream();
            var buffer = new byte[4096];
            var contentLength = -1;
            var headerText = string.Empty;

            while (contentLength < 0 || request.Length < headerText.Length + 4 + contentLength)
            {
                var read = await stream.ReadAsync(buffer);
                if (read == 0)
                    break;

                request.Write(buffer, 0, read);
                var bytes = request.ToArray();
                headerText = System.Text.Encoding.ASCII.GetString(bytes);
                var headerEnd = headerText.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (headerEnd >= 0)
                {
                    var contentLengthLine = headerText
                        .Split("\r\n", StringSplitOptions.RemoveEmptyEntries)
                        .Single(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                    contentLength = int.Parse(contentLengthLine["Content-Length:".Length..].Trim());
                }
            }

            var payloadStart = headerText.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
            var payload = request.ToArray()[payloadStart..];
            requestReceived.TrySetResult(payload);

            var response = System.Text.Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(response);
        });

        var options = new TelemetryOptions
        {
            LoggingServiceName = "test-service",
            LoggingOtlpEndpoint = $"http://127.0.0.1:{endpoint.Port}/v1/logs",
            LoggingOtlpProtocol = TracingOtlpProtocol.HttpProtobuf,
            LoggingOtlpScheduledDelayMilliseconds = 50,
            LoggingOtlpExporterTimeoutMilliseconds = 5000,
            LoggingOtlpRequestTimeoutMilliseconds = 5000
        };

        var loggerOptions = LogExportExtensions.CreateLoggerOptions(options, "test-version");
        using (var provider = new OpenTelemetryLoggerProvider(
            new TestOptionsMonitor<OpenTelemetryLoggerOptions>(loggerOptions)))
        using (var activity = new Activity("otlp-http-log")
            .SetIdFormat(ActivityIdFormat.W3C)
            .Start())
        {
            provider.CreateLogger("tests").LogInformation("HTTP export {item_count}", 3);
        }

        var payload = await requestReceived.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await receiver;

        Assert.NotEmpty(payload);
        Assert.Contains(
            "test-service",
            System.Text.Encoding.UTF8.GetString(payload),
            StringComparison.Ordinal);
    }
}
