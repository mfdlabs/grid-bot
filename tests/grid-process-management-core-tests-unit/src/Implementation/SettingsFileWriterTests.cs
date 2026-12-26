namespace Grid.ProcessManagement.Core.Tests.Unit.Implementation;

using System;
using System.IO;
using System.Collections.Generic;

using Xunit;

using Grid.Testing;
using ClientSettings.Client;
using Grid.ProcessManagement.Core;

/// <summary>
/// Tests settings-file writing behavior.
/// </summary>
public sealed class SettingsFileWriterTests
{
    /// <summary>
    /// Verifies construction rejects a null logger.
    /// </summary>
    [Fact]
    public void ConstructorRejectsNullLogger()
    {
        Assert.Throws<ArgumentNullException>(() => new SettingsFileWriter(null));
    }

    /// <summary>
    /// Verifies a missing settings file is created.
    /// </summary>
    [Fact]
    public void WriteSettingsFileCreatesNewFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "settings.json");

        try
        {
            var writer = new SettingsFileWriter(new CapturingLogger());

            Assert.True(writer.WriteSettingsFile(path, CreateSettings()));
            Assert.True(File.Exists(path));
            Assert.Contains("applicationSettings", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// Verifies an existing settings file is replaced.
    /// </summary>
    [Fact]
    public void WriteSettingsFileReplacesExistingFile()
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllText(path, "old");
            var writer = new SettingsFileWriter(new CapturingLogger());

            Assert.True(writer.WriteSettingsFile(path, CreateSettings()));
            Assert.NotEqual("old", File.ReadAllText(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Verifies an invalid destination reports failure after bounded attempts.
    /// </summary>
    [Fact]
    public void WriteSettingsFileReturnsFalseForInvalidDestination()
    {
        var logger = new CapturingLogger();
        var writer = new SettingsFileWriter(logger);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing", "settings.json");

        Assert.False(writer.WriteSettingsFile(path, CreateSettings()));
        Assert.Contains(logger.Entries, entry => entry.Message.Contains("failed", StringComparison.OrdinalIgnoreCase));
    }

    private static ClientApplicationSettingsResponse CreateSettings()
        => new()
        {
            ApplicationSettings = new Dictionary<string, object>
            {
                ["Test"] = "Value"
            }
        };
}
