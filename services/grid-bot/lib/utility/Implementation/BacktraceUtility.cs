namespace Grid.Bot.Utility;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Prometheus;
using Grid.Bot.Metrics;

using Microsoft.Extensions.Options;

using Backtrace;
using Backtrace.Model;
using Backtrace.Interfaces;

using Logging;
using StructuredLogger = Microsoft.Extensions.Logging.ILogger;
using StructuredEventId = Microsoft.Extensions.Logging.EventId;
using StructuredLogLevel = Microsoft.Extensions.Logging.LogLevel;

/// <summary>
/// Utility for interacting with Backtrace.
/// </summary>
public class BacktraceUtility : IBacktraceUtility
{
    private readonly ILogger _logger;
    private readonly Microsoft.Extensions.Logging.ILogger<BacktraceUtility> _structuredLogger;
    private readonly BacktraceClient _client;

    private static readonly Counter _uploadExceptionCounter = GridBotMetrics.Backtrace.Uploads;

    internal const int ExceptionUploadEventId = 1400;
    internal const int LogFileUploadEventId = 1401;
    internal const int LogFileDeleteEventId = 1402;

    /// <summary>
    /// Construct a new instance of <see cref="BacktraceUtility"/>.
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/>.</param>
    /// <param name="backtraceOptions">The <see cref="BacktraceOptions"/>.</param>
    /// <param name="structuredLogger">The structured logger.</param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="backtraceOptions"/> cannot be null.
    /// - <paramref name="logger"/> cannot be null.
    /// - <paramref name="structuredLogger"/> cannot be null.
    /// </exception>
    public BacktraceUtility(
        ILogger logger,
        Microsoft.Extensions.Logging.ILogger<BacktraceUtility> structuredLogger,
        IOptionsMonitor<BacktraceOptions> backtraceOptions)
    {
        if (backtraceOptions == null)
            throw new ArgumentNullException(nameof(backtraceOptions));
            
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _structuredLogger = structuredLogger ?? throw new ArgumentNullException(nameof(structuredLogger));

        var backtraceSettings = backtraceOptions.CurrentValue;

        if (!string.IsNullOrEmpty(backtraceSettings.BacktraceUrl))
        {
            var bckTraceCreds = new BacktraceCredentials(
                backtraceSettings.BacktraceUrl,
                backtraceSettings.BacktraceToken
            );

            _client = new BacktraceClient(bckTraceCreds);
        }
    }

    /// <inheritdoc cref="IBacktraceUtility.Client"/>
    public IBacktraceClient Client => _client;

    /// <inheritdoc cref="IBacktraceUtility.UploadException(Exception)"/>
    public void UploadException(Exception ex)
    {
        if (ex == null)
            return;

        _uploadExceptionCounter.Inc();

        Task.Factory.StartNew(() =>
        {
            try
            {
                LogExceptionUpload(_structuredLogger, "started");

                _client?.Send(ex);

                LogExceptionUpload(_structuredLogger, "success");
            }
            catch (Exception e)
            {
                LogExceptionUpload(_structuredLogger, "failure", e);
            }
        });
    }

    private static bool IsFileLocked(string filePath)
    {
        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.None);

            stream.Close();
        }
        catch (IOException)
        {
            return true;
        }

        return false;
    }

    /// <inheritdoc cref="IBacktraceUtility.UploadAllLogFiles(bool)"/>
    public BacktraceResult UploadAllLogFiles(bool delete = true)
    {
        string[] logFiles;
        try
        {
            logFiles = (
                from file in Directory.EnumerateFiles(Logger.LogFileBaseDirectory)
                // Do not include files that are in use.
                where File.Exists(file) && !IsFileLocked(file)
                select file
            ).ToArray();
        }
        catch (Exception ex)
        {
            LogLogFileUpload(_structuredLogger, 0, delete, "failure", ex);
            throw;
        }

        if (logFiles.Length == 0)
        {
            LogLogFileUpload(_structuredLogger, 0, delete, "no_files");
        
            return null;
        }

        BacktraceResult result;
        try
        {
            result = _client?.Send("Log files upload", attachmentPaths: logFiles.ToList());
            LogLogFileUpload(_structuredLogger, logFiles.Length, delete, "success");
        }
        catch (Exception ex)
        {
            LogLogFileUpload(_structuredLogger, logFiles.Length, delete, "failure", ex);
            throw;
        }

        if (delete)
        {
            foreach (var logFile in logFiles)
            {
                if (logFile == _logger.FullyQualifiedFileName) continue;
                
                try
                {
                    File.Delete(logFile);
                    LogLogFileDelete(_structuredLogger, 1, true, "success");
                }
                catch (Exception ex)
                {
                    LogLogFileDelete(_structuredLogger, 1, true, "failure", ex);
                    throw;
                }
            }
        }

        return result;
    }

    internal static void LogExceptionUpload(StructuredLogger logger, string outcome, Exception exception = null)
        => LogOperation(
            logger,
            ExceptionUploadEventId,
            "BacktraceExceptionUpload",
            "exception_upload",
            0,
            false,
            outcome,
            exception);

    internal static void LogLogFileUpload(StructuredLogger logger, int fileCount, bool delete, string outcome, Exception exception = null)
        => LogOperation(
            logger,
            LogFileUploadEventId,
            "BacktraceLogFileUpload",
            "log_file_upload",
            fileCount,
            delete,
            outcome,
            exception);

    internal static void LogLogFileDelete(StructuredLogger logger, int fileCount, bool delete, string outcome, Exception exception = null)
        => LogOperation(
            logger,
            LogFileDeleteEventId,
            "BacktraceLogFileDelete",
            "log_file_delete",
            fileCount,
            delete,
            outcome,
            exception);

    private static void LogOperation(
        StructuredLogger logger,
        int eventId,
        string eventName,
        string operation,
        int fileCount,
        bool delete,
        string outcome,
        Exception exception)
    {
        var fields = new[]
        {
            new KeyValuePair<string, object>("operation", operation),
            new KeyValuePair<string, object>("file_count", fileCount),
            new KeyValuePair<string, object>("delete", delete),
            new KeyValuePair<string, object>("outcome", outcome)
        };

        logger.Log(
            exception is null ? StructuredLogLevel.Information : StructuredLogLevel.Error,
            new StructuredEventId(eventId, eventName),
            fields,
            exception,
            static (state, _) => $"Backtrace operation {state[0].Value} completed with outcome {state[3].Value}; file_count={state[1].Value}; delete={state[2].Value}");
    }
}
