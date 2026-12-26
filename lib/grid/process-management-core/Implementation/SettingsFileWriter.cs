namespace Grid.ProcessManagement.Core;

using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Diagnostics;

using Newtonsoft.Json;

using Microsoft.Extensions.Logging;

using ClientSettings.Client;

/// <inheritdoc cref="ISettingsFileWriter"/>
public class SettingsFileWriter : ISettingsFileWriter
{

    private const int _MaxAttempts = 3;
    private const int _SleepIntervalMilliseconds = 50;

    private readonly ILogger _Logger;

    /// <summary>
    /// Constructs a new instance of <see cref="SettingsFileWriter"/>
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/></param>
    /// <exception cref="ArgumentNullException"><paramref name="logger"/> cannot be null.</exception>
    public SettingsFileWriter(ILogger logger)
    {
        _Logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc cref="ISettingsFileWriter.WriteSettingsFile(string, ClientApplicationSettingsResponse)"/>
    public bool WriteSettingsFile(string filePath, ClientApplicationSettingsResponse rccApplicationSettings)
    {
        var fileContents = JsonConvert.SerializeObject(rccApplicationSettings);
        var stopwatch = Stopwatch.StartNew();

        for (int i = 0; i < _MaxAttempts; i++)
        {
            try
            {
                _Logger.LogInformation(
                    "Settings file write started; path={path}, attempt={attempt}, max_attempts={max_attempts}",
                    filePath,
                    i + 1,
                    _MaxAttempts);

                TryWriteSettingsFile(filePath, fileContents, filePath + ".tmp");

                _Logger.LogInformation(
                    "Settings file write completed; path={path}, attempts={attempts}, duration_ms={duration_ms}, outcome=success",
                    filePath,
                    i + 1,
                    stopwatch.ElapsedMilliseconds);
                return true;
            }
            catch (Exception ex)
            {
                _Logger.LogWarning(
                    "Settings file write attempt failed; path={path}, attempt={attempt}, error_type={error_type}",
                    filePath,
                    i + 1,
                    ex.GetType().Name);
            }

            Thread.Sleep(_SleepIntervalMilliseconds);
        }

        _Logger.LogError(
            "Settings file write failed; path={path}, attempts={attempts}, duration_ms={duration_ms}, outcome=failed",
            filePath,
            _MaxAttempts,
            stopwatch.ElapsedMilliseconds);
        return false;
    }

    private void TryWriteSettingsFile(string filePath, string fileContents, string tempFilePath)
    {
        if (File.Exists(filePath))
        {
            _Logger.LogDebug("Settings file replacement started; path={path}, temporary_path={temporary_path}", filePath, tempFilePath);
            File.WriteAllText(tempFilePath, fileContents, Encoding.ASCII);

            _Logger.LogDebug("Settings file replacement completing; path={path}, temporary_path={temporary_path}", filePath, tempFilePath);
            File.Replace(tempFilePath, filePath, null, true);

            return;
        }

        _Logger.LogDebug("Settings file creation started; path={path}", filePath);

        File.WriteAllText(filePath, fileContents, Encoding.ASCII);
    }
}
