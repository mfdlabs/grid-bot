namespace Grid.Bot.Utility;

using System;
using System.Linq;
using System.Collections.Generic;

using Discord;

using Prometheus;

using Microsoft.Extensions.Options;

using Grid.Bot.Metrics;

/// <summary>
/// Utility class for administration.
/// </summary>
/// <remarks>
/// Construct a new instance of <see cref="AdminUtility"/>.
/// </remarks>
/// <param name="discordRolesOptions">The <see cref="DiscordRolesOptions"/>.</param>
/// <param name="settingsWriter">The <see cref="ISettingsWriter"/>.</param>
/// <exception cref="ArgumentNullException">
/// - <paramref name="discordRolesOptions"/> cannot be null.
/// - <paramref name="settingsWriter"/> cannot be null.
/// </exception>
public class AdminUtility(IOptionsMonitor<DiscordRolesOptions> discordRolesOptions, ISettingsWriter settingsWriter) : IAdminUtility
{
    private readonly IOptionsMonitor<DiscordRolesOptions> _discordRolesOptions = discordRolesOptions ?? throw new ArgumentNullException(nameof(discordRolesOptions));
    private readonly ISettingsWriter _settingsWriter = settingsWriter ?? throw new ArgumentNullException(nameof(settingsWriter));

    private static readonly Counter.Child _usersBlacklistedCounter = GridBotMetrics.Admin.RoleChanges.WithLabels(MetricLabelValues.RoleChange.Blacklisted);
    private static readonly Counter.Child _usersUnblacklistedCounter = GridBotMetrics.Admin.RoleChanges.WithLabels(MetricLabelValues.RoleChange.Unblacklisted);
    private static readonly Counter.Child _usersPrivilagedCounter = GridBotMetrics.Admin.RoleChanges.WithLabels(MetricLabelValues.RoleChange.Privileged);
    private static readonly Counter.Child _adminUsersDemotedCounter = GridBotMetrics.Admin.RoleChanges.WithLabels(MetricLabelValues.RoleChange.AdminDemoted);
    private static readonly Counter.Child _privilegedUsersDemotedCounter = GridBotMetrics.Admin.RoleChanges.WithLabels(MetricLabelValues.RoleChange.PrivilegedDemoted);
    private static readonly Counter.Child _usersPromotedCounter = GridBotMetrics.Admin.RoleChanges.WithLabels(MetricLabelValues.RoleChange.Promoted);

    private DiscordRolesOptions _discordRolesSettings => _discordRolesOptions.CurrentValue;

    // IAdminUtility is synchronous, and each write must be visible before the next role check.
    private void WriteIds(string key, IEnumerable<ulong> ids)
        => _settingsWriter.SetAsync(DiscordRolesOptions.SectionName, key, string.Join(',', ids)).GetAwaiter().GetResult();

    /// <inheritdoc cref="IAdminUtility.IsInRole(IUser, BotRole)"/>
    public bool IsInRole(IUser user, BotRole botRole = BotRole.Default)
    {
        return botRole switch
        {
            BotRole.Default => true,
            BotRole.Privileged => UserIsPrivilaged(user),
            BotRole.Administrator => UserIsAdmin(user),
            BotRole.Owner => UserIsOwner(user),
            _ => true,
        };
    }

    /// <inheritdoc cref="IAdminUtility.UserIsOwner(IUser)"/>
    public bool UserIsOwner(IUser user) 
        => user.Id == _discordRolesSettings.BotOwnerId;

    /// <inheritdoc cref="IAdminUtility.UserIsAdmin(IUser)"/>
    public bool UserIsAdmin(IUser user) 
        => UserIsOwner(user) || _discordRolesSettings.AdminUserIds.Contains(user.Id);

    /// <inheritdoc cref="IAdminUtility.UserIsPrivilaged(IUser)"/>
    public bool UserIsPrivilaged(IUser user)
        => UserIsAdmin(user) || _discordRolesSettings.HigherPrivilagedUserIds.Contains(user.Id);

    /// <inheritdoc cref="IAdminUtility.UserIsBlacklisted(IUser)"/>
    public bool UserIsBlacklisted(IUser user)
        => !UserIsOwner(user) && _discordRolesSettings.BlacklistedUserIds.Contains(user.Id);

    /// <inheritdoc cref="IAdminUtility.SetUserAsPrivilaged(IUser)"/>
    public void SetUserAsPrivilaged(IUser user)
    {
        if (UserIsAdmin(user))
        {
            _adminUsersDemotedCounter.Inc();

            // Remove from admin
            var adminUserIds = _discordRolesSettings.AdminUserIds.ToList();

            adminUserIds.Remove(user.Id);

            WriteIds(nameof(DiscordRolesOptions.AdminUserIds), adminUserIds);
        }

        if (!UserIsPrivilaged(user))
        {
            _usersPrivilagedCounter.Inc();

            // Add to privilaged
            var higherPrivilagedUserIds = _discordRolesSettings.HigherPrivilagedUserIds.ToList();

            higherPrivilagedUserIds.Add(user.Id);

            WriteIds(nameof(DiscordRolesOptions.HigherPrivilagedUserIds), higherPrivilagedUserIds);
        }
    }

    /// <inheritdoc cref="IAdminUtility.SetUserAsNormal(IUser)"/>
    public void SetUserAsNormal(IUser user)
    {
        if (UserIsAdmin(user))
        {
            _adminUsersDemotedCounter.Inc();

            // Remove from admin
            var adminUserIds = _discordRolesSettings.AdminUserIds.ToList();

            adminUserIds.Remove(user.Id);

            WriteIds(nameof(DiscordRolesOptions.AdminUserIds), adminUserIds);
        }

        if (UserIsPrivilaged(user))
        {
            _privilegedUsersDemotedCounter.Inc();

            // Remove from privilaged
            var higherPrivilagedUserIds = _discordRolesSettings.HigherPrivilagedUserIds.ToList();

            higherPrivilagedUserIds.Remove(user.Id);

            WriteIds(nameof(DiscordRolesOptions.HigherPrivilagedUserIds), higherPrivilagedUserIds);
        }
    }

    /// <inheritdoc cref="IAdminUtility.BlacklistUser(IUser)"/>
    public void BlacklistUser(IUser user)
    {
        if (!UserIsBlacklisted(user))
        {
            _usersBlacklistedCounter.Inc();

            // Add to blacklist
            var blacklistedUserIds = _discordRolesSettings.BlacklistedUserIds.ToList();

            blacklistedUserIds.Add(user.Id);

            WriteIds(nameof(DiscordRolesOptions.BlacklistedUserIds), blacklistedUserIds);
        }
    }

    /// <inheritdoc cref="IAdminUtility.UnblacklistUser(IUser)"/>
    public void UnblacklistUser(IUser user)
    {
        if (UserIsBlacklisted(user))
        {
            _usersUnblacklistedCounter.Inc();

            // Remove from blacklist
            var blacklistedUserIds = _discordRolesSettings.BlacklistedUserIds.ToList();

            blacklistedUserIds.Remove(user.Id);

            WriteIds(nameof(DiscordRolesOptions.BlacklistedUserIds), blacklistedUserIds);
        }
    }

    /// <inheritdoc cref="IAdminUtility.SetUserAsAdmin(IUser)"/>
    public void SetUserAsAdmin(IUser user)
    {
        if (!UserIsAdmin(user) && UserIsPrivilaged(user))
        {
            _privilegedUsersDemotedCounter.Inc();

            // Remove from privilaged
            var higherPrivilagedUserIds = _discordRolesSettings.HigherPrivilagedUserIds.ToList();

            higherPrivilagedUserIds.Remove(user.Id);

            WriteIds(nameof(DiscordRolesOptions.HigherPrivilagedUserIds), higherPrivilagedUserIds);
        }

        if (!UserIsAdmin(user))
        {
            _usersPromotedCounter.Inc();

            // Add to admin
            var adminUserIds = _discordRolesSettings.AdminUserIds.ToList();

            adminUserIds.Add(user.Id);

            WriteIds(nameof(DiscordRolesOptions.AdminUserIds), adminUserIds);
        }
    }
}
