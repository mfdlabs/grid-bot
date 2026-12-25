namespace Grid.Bot.Observability;

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Diagnostics;
using System.IO.Compression;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;

/// <summary>
/// Writes Microsoft.Extensions.Logging records as JSON lines to a file.
/// </summary>
public sealed class JsonFileLoggerProvider : ILoggerProvider, ISupportExternalScope
{
    private sealed class JsonFileLogger(
    string categoryName,
    JsonFileLoggerProvider provider) : ILogger
    {
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull
            => provider._scopeProvider.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception exception,
            Func<TState, Exception, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var record = new Dictionary<string, object>
            {
                ["timestamp"] = DateTimeOffset.UtcNow,
                ["log_level"] = logLevel.ToString(),
                ["category"] = categoryName,
                ["event_id"] = eventId.Id,
                ["event_name"] = eventId.Name,
                ["message"] = LogRedaction.RedactText(formatter(state, exception)),
            };

            AddState(record, state);
            LogContext.Enrich(record, categoryName);

            var scopes = new List<object>();
            provider._scopeProvider.ForEachScope((scope, values) => values.Add(Normalize(scope)), scopes);

            if (scopes.Count > 0)
                record["scopes"] = scopes;

            if (Activity.Current is { } activity)
            {
                record["trace_id"] = activity.TraceId.ToString();
                record["span_id"] = activity.SpanId.ToString();
            }

            if (exception is not null)
            {
                record["exception_type"] = exception.GetType().FullName;
                record["exception_message"] = LogRedaction.RedactText(exception.Message);
            }

            var line = JsonSerializer.Serialize(record);

            provider.Write(line);
        }

        private static void AddState<TState>(Dictionary<string, object> record, TState state)
        {
            if (state is not IEnumerable<KeyValuePair<string, object>> values)
                return;

            foreach (var pair in values.Where(pair => pair.Key != "{OriginalFormat}"))
                record[pair.Key] = LogRedaction.RedactValue(pair.Key, Normalize(pair.Value));
        }

        private static object Normalize(object value)
            => value switch
            {
                null => null,
                string or bool or byte or sbyte or short or ushort or int or uint
                    or long or ulong or float or double or decimal => value,
                Enum item => item.ToString(),
                DateTime item => item,
                DateTimeOffset item => item,
                Guid item => item.ToString(),
                _ => value.ToString()
            };
    }

    private readonly string _directory;
    private readonly string _fileName;
    private readonly long _maxFileSizeBytes;
    private readonly int _retainedFileCount;
    private readonly bool _compressRotatedFiles;
    private readonly long _maxDirectorySizeBytes;
    private readonly object _sync = new();
    private StreamWriter _writer;
    private IExternalScopeProvider _scopeProvider = new LoggerExternalScopeProvider();

    /// <summary>
    /// Creates a file logger provider.
    /// </summary>
    /// <param name="directory">The output directory.</param>
    /// <param name="fileName">The output file name.</param>
    /// <param name="maxFileSizeBytes">The maximum active file size before rotation.</param>
    /// <param name="retainedFileCount">The number of rotated files to retain.</param>
    /// <param name="compressRotatedFiles">Whether rotated files should be gzip compressed.</param>
    /// <param name="maxDirectorySizeBytes">The maximum combined size of active and rotated files.</param>
    /// <exception cref="ArgumentException">
    /// - Thrown if the directory or file name is null or whitespace.
    /// - Thrown if the max file size, retained file count, or max directory size are out of range.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    /// - Thrown if the scope provider is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// - Thrown if the max file size, retained file count, or max directory size are out of range.
    /// </exception>
    public JsonFileLoggerProvider(
        string directory,
        string fileName,
        long maxFileSizeBytes = 100 * 1024 * 1024,
        int retainedFileCount = 7,
        bool compressRotatedFiles = true,
        long maxDirectorySizeBytes = 1024 * 1024 * 1024)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("A log directory is required.", nameof(directory));

        if (string.IsNullOrWhiteSpace(fileName))
            throw new ArgumentException("A log file name is required.", nameof(fileName));

        if (maxFileSizeBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxFileSizeBytes));

        if (retainedFileCount < 0)
            throw new ArgumentOutOfRangeException(nameof(retainedFileCount));

        if (maxDirectorySizeBytes < maxFileSizeBytes)
            throw new ArgumentOutOfRangeException(nameof(maxDirectorySizeBytes));

        _directory = directory;
        _fileName = fileName;
        _maxFileSizeBytes = maxFileSizeBytes;
        _retainedFileCount = retainedFileCount;
        _compressRotatedFiles = compressRotatedFiles;
        _maxDirectorySizeBytes = maxDirectorySizeBytes;
        Directory.CreateDirectory(directory);
        _writer = OpenWriter();
        EnforceRetention();
    }

    /// <summary>
    /// Gets the full path for the configured log file.
    /// </summary>
    /// <param name="directory">The output directory.</param>
    /// <param name="fileName">The output file name.</param>
    /// <returns>The full log file path.</returns>
    public static string GetPath(string directory, string fileName)
        => Path.GetFullPath(Path.Combine(directory, fileName));

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
        => new JsonFileLogger(categoryName, this);

    /// <inheritdoc />
    public void SetScopeProvider(IExternalScopeProvider scopeProvider)
        => _scopeProvider = scopeProvider ?? throw new ArgumentNullException(nameof(scopeProvider));

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_sync)
            _writer.Dispose();
    }

    private StreamWriter OpenWriter()
        => new(
            new FileStream(
                Path.Combine(_directory, _fileName),
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            AutoFlush = true
        };

    private void Write(string line)
    {
        lock (_sync)
        {
            var bytes = Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
            if (_writer.BaseStream.Length + bytes > _maxFileSizeBytes)
                Rotate();

            EnforceQuota(bytes);
            _writer.WriteLine(line);
        }
    }

    private void Rotate()
    {
        _writer.Dispose();

        var activePath = Path.Combine(_directory, _fileName);
        if (File.Exists(activePath) && new FileInfo(activePath).Length > 0)
        {
            for (var index = _retainedFileCount - 1; index >= 1; index--)
            {
                MoveRotated(index, index + 1);
            }

            if (_retainedFileCount > 0)
            {
                var rotatedPath = GetRotatedPath(1);
                File.Move(activePath, rotatedPath, overwrite: true);
                if (_compressRotatedFiles)
                    Compress(rotatedPath);
            }
            else
            {
                File.Delete(activePath);
            }
        }

        _writer = OpenWriter();
        EnforceRetention();
    }

    private string GetRotatedPath(int index)
        => Path.Combine(_directory, $"{_fileName}.{index}");

    private void MoveRotated(int sourceIndex, int targetIndex)
    {
        var source = GetRotatedPath(sourceIndex);
        var target = GetRotatedPath(targetIndex);
        var compressedSource = $"{source}.gz";
        var compressedTarget = $"{target}.gz";

        if (File.Exists(compressedTarget))
            File.Delete(compressedTarget);

        if (File.Exists(target))
            File.Delete(target);

        if (File.Exists(compressedSource))
            File.Move(compressedSource, compressedTarget);
        else if (File.Exists(source))
            File.Move(source, target);
    }

    private void Compress(string path)
    {
        var compressedPath = $"{path}.gz";
        using (var source = File.OpenRead(path))
        using (var target = File.Create(compressedPath))
        using (var gzip = new GZipStream(target, CompressionLevel.Fastest))
            source.CopyTo(gzip);

        File.Delete(path);
    }

    private void EnforceRetention()
    {
        var rotatedFiles = Directory.EnumerateFiles(_directory, $"{_fileName}.*")
            .Where(path => TryGetRotationIndex(path, out _))
            .OrderByDescending(path => GetRotationIndex(path))
            .ToList();

        foreach (var file in rotatedFiles.Where(file => GetRotationIndex(file) > _retainedFileCount))
            File.Delete(file);
    }

    private int GetRotationIndex(string path)
    {
        return TryGetRotationIndex(path, out var index) ? index : int.MaxValue;
    }

    private bool TryGetRotationIndex(string path, out int index)
    {
        index = 0;
        var fileName = Path.GetFileName(path);
        if (!fileName.StartsWith($"{_fileName}.", StringComparison.Ordinal))
            return false;

        var suffix = fileName[(_fileName.Length + 1)..].Split('.').First();
        return int.TryParse(suffix, out index);
    }

    private void EnforceQuota(long incomingBytes = 0)
    {
        EnforceRetention();
        var files = Directory.EnumerateFiles(_directory, $"{_fileName}*")
            .Select(path => new FileInfo(path))
            .OrderBy(file => file.FullName == Path.Combine(_directory, _fileName) ? 1 : 0)
            .ThenBy(file => file.LastWriteTimeUtc)
            .ToList();

        var total = files.Sum(file => file.Length);
        foreach (var file in files)
        {
            if (total + incomingBytes <= _maxDirectorySizeBytes || file.FullName == Path.Combine(_directory, _fileName))
                break;

            total -= file.Length;
            File.Delete(file.FullName);
        }
    }
}
