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
                _Logger.Information(
                    "Settings file write started; path={0}, attempt={1}, max_attempts={2}",
                    filePath,
                    i + 1,
                    _MaxAttempts);

                TryWriteSettingsFile(filePath, fileContents, filePath + ".tmp");

                _Logger.Information(
                    "Settings file write completed; path={0}, attempts={1}, duration_ms={2}, outcome=success",
                    filePath,
                    i + 1,
                    stopwatch.ElapsedMilliseconds);
                return true;
            }
            catch (Exception ex)
            {
                _Logger.Warning(
                    "Settings file write attempt failed; path={0}, attempt={1}, error_type={2}",
                    filePath,
                    i + 1,
                    ex.GetType().Name);
            }

            Thread.Sleep(_SleepIntervalMilliseconds);
        }

        _Logger.Error(
            $"Settings file write failed; path={filePath}, attempts={_MaxAttempts}, duration_ms={stopwatch.ElapsedMilliseconds}, outcome=failed");
        return false;
    }

    private void TryWriteSettingsFile(string filePath, string fileContents, string tempFilePath)
    {
        if (File.Exists(filePath))
        {
            _Logger.Debug("Settings file replacement started; path={0}, temporary_path={1}", filePath, tempFilePath);
            File.WriteAllText(tempFilePath, fileContents, Encoding.ASCII);

            _Logger.Debug("Settings file replacement completing; path={0}, temporary_path={1}", filePath, tempFilePath);
            File.Replace(tempFilePath, filePath, null, true);

            return;
        }

        _Logger.Debug("Settings file creation started; path={0}", filePath);

        File.WriteAllText(filePath, fileContents, Encoding.ASCII);
    }
}
