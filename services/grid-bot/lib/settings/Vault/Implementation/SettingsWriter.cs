namespace Grid.Bot;

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

using VaultSharp;
using VaultSharp.V1.SecretsEngines.KeyValue.V2;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

/// <summary>
/// Default <see cref="ISettingsWriter"/>.
/// </summary>
/// <param name="client">The Vault client, or null when Vault is not in use.</param>
/// <param name="mount">The Vault KV v2 mount point.</param>
/// <param name="runtime">The runtime configuration provider.</param>
/// <param name="logger">The structured logger.</param>
/// <exception cref="ArgumentNullException">
/// - <paramref name="runtime"/> cannot be null.
/// - <paramref name="logger"/> cannot be null.
/// </exception>
public class SettingsWriter(
    IVaultClient client,
    string mount,
    RuntimeConfigurationProvider runtime,
    ILogger<SettingsWriter> logger) : ISettingsWriter
{
    private readonly IVaultClient _client = client;
    private readonly string _mount = mount;
    private readonly RuntimeConfigurationProvider _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
    private readonly ILogger<SettingsWriter> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    internal const int SettingsWriteStartedEventId = 1600;
    internal const int SettingsWriteCompletedEventId = 1601;
    internal const int SettingsWriteFailedEventId = 1602;

    /// <inheritdoc cref="ISettingsWriter.SetAsync(string, string, string)"/>
    public Task SetAsync(string section, string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Value cannot be null or whitespace.", nameof(key));

        return SetAsync(section, new Dictionary<string, string> { [key] = value });
    }

    /// <inheritdoc cref="ISettingsWriter.SetAsync(string, IReadOnlyDictionary{string, string})"/>
    public async Task SetAsync(string section, IReadOnlyDictionary<string, string> values)
    {
        if (string.IsNullOrWhiteSpace(section)) throw new ArgumentException("Value cannot be null or whitespace.", nameof(section));
        ArgumentNullException.ThrowIfNull(values);

        if (!GridBotVaultConfigurationExtensions.SectionPaths.TryGetValue(section, out var path))
            throw new ArgumentException($"Section '{section}' is not mapped to a Vault path.", nameof(section));

        _runtime.SetMany(values.Select(pair => new KeyValuePair<string, string>(ConfigurationPath.Combine(section, pair.Key), pair.Value)));

        LogWriteStarted(_logger, section, path, values.Count, _client is not null);

        if (_client == null)
        {
            LogWriteCompleted(_logger, section, values.Count, "runtime_only");
            return;
        }

        try
        {
            await _client.V1.Secrets.KeyValue.V2.PatchSecretAsync(
                path,
                new PatchSecretDataRequest { Data = values.ToDictionary(pair => pair.Key, pair => (object)pair.Value) },
                _mount
            ).ConfigureAwait(false);

            LogWriteCompleted(_logger, section, values.Count, "vault");
        }
        catch (Exception ex)
        {
            LogWriteFailed(_logger, section, values.Count, ex);
            throw;
        }
    }

    internal static void LogWriteStarted(ILogger<SettingsWriter> logger, string section, string path, int valueCount, bool vaultEnabled)
        => logger.LogInformation(
            new EventId(SettingsWriteStartedEventId, "SettingsWriteStarted"),
            "Settings write started for {section}; path: {path}; value count: {value_count}; Vault enabled: {vault_enabled}",
            section,
            path,
            valueCount,
            vaultEnabled);

    internal static void LogWriteCompleted(ILogger<SettingsWriter> logger, string section, int valueCount, string outcome)
        => logger.LogInformation(
            new EventId(SettingsWriteCompletedEventId, "SettingsWriteCompleted"),
            "Settings write completed for {section}; value count: {value_count}; outcome: {outcome}",
            section,
            valueCount,
            outcome);

    internal static void LogWriteFailed(ILogger<SettingsWriter> logger, string section, int valueCount, Exception exception)
        => logger.LogError(
            new EventId(SettingsWriteFailedEventId, "SettingsWriteFailed"),
            exception,
            "Settings write failed for {section}; value count: {value_count}; outcome: {outcome}",
            section,
            valueCount,
            "failure");
}
