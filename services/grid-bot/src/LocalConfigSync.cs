namespace Grid.Bot;

using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Extensions;
using Utility;

/// <summary>
/// Syncs the Vault secrets with the current options structure from the local configuration.
/// </summary>
internal static class LocalConfigSync
{
    /// <summary>
    /// Adds settings missing from Vault (using the environment or default value) and removes settings
    /// that no longer exist, leaving existing Vault values untouched.
    /// </summary>
    /// <param name="dryRun">When true, only reports the changes.</param>
    public static async Task RunAsync(bool dryRun)
    {
        var services = new ServiceCollection();

        services.AddAppConfiguration(localOnly: true);
        services.AddGlobalLogger();

        using var provider = services.BuildServiceProvider();
        var structuredLogger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Grid.Bot.LocalConfigSync");

        structuredLogger.LogInformation(
            "Syncing local configuration to Vault and exiting; dry_run={dry_run}",
            dryRun);

        var global = provider.GetRequiredService<IOptions<GlobalOptions>>().Value;
        if (string.IsNullOrWhiteSpace(global.VaultAddress))
        {
            structuredLogger.LogWarning("No Vault address is configured; nothing to sync");

            return;
        }

        var client = new VaultFactory(
            provider.GetRequiredService<ILoggerFactory>().CreateLogger<VaultFactory>())
            .CreateClient(global.VaultAddress, global.VaultCredential);
        var synchronizer = new VaultSettingsSynchronizer(
            client,
            EnvironmentDataProvider.VaultMountPath,
            structuredLogger);

        foreach (var section in SettingsSections.All)
        {
            var optionsType = typeof(IOptions<>).MakeGenericType(section.OptionsType);
            var options = optionsType.GetProperty(nameof(IOptions<>.Value)).GetValue(provider.GetRequiredService(optionsType));

            var values = section.OptionsType
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.CanWrite && property.GetIndexParameters().Length == 0)
                .ToDictionary(property => property.Name, property => SettingsValueFormatter.Format(property.GetValue(options)));

            await synchronizer.SyncAsync(GridBotVaultConfigurationExtensions.SectionPaths[section.Name], values, dryRun);
        }
    }
}
