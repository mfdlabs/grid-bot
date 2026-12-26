namespace Grid.Bot;

/// <summary>
/// Maps a Vault secret path to a configuration section.
/// </summary>
/// <param name="Section">The section, or null for the root.</param>
/// <param name="Path">The secret path relative to the source's prefix.</param>
#pragma warning disable GRID004 // Place types in the appropriate folder
public sealed record VaultSecretMapping(string Section, string Path);
#pragma warning restore GRID004 // Place types in the appropriate folder

