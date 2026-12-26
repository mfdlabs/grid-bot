namespace Grid.Bot;

using System;

/// <summary>
/// A migrated options section.
/// </summary>
/// <param name="Name">The configuration section name.</param>
/// <param name="OptionsType">The options class bound from the section.</param>
public sealed record SettingsSection(string Name, Type OptionsType);
