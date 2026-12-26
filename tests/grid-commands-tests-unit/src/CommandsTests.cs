namespace Grid.Commands.Tests.Unit;

using System;
using System.Collections.Generic;

using Xunit;

/// <summary>
/// Tests Grid command metadata and settings preservation.
/// </summary>
public sealed class CommandsTests
{
    /// <summary>
    /// Verifies execute-script command metadata and settings.
    /// </summary>
    [Fact]
    public void ExecuteScriptCommandPreservesSettingsAndMetadata()
    {
        var settings = new ExecuteScriptSettings("Test", new Dictionary<string, object>());
        var command = new ExecuteScriptCommand(settings);

        Assert.Equal("ExecuteScript", command.Mode);
        Assert.Equal(1, command.MessageVersion);
        Assert.Same(settings, command.Settings);
    }

    /// <summary>
    /// Verifies evict-player command metadata and settings.
    /// </summary>
    [Fact]
    public void EvictPlayerCommandPreservesSettingsAndMetadata()
    {
        var settings = new EvictPlayerSettings(1234);
        var command = new EvictPlayerCommand(settings);

        Assert.Equal("EvictPlayer", command.Mode);
        Assert.Equal(1, command.MessageVersion);
        Assert.Same(settings, command.Settings);
        Assert.Equal(1234, command.Settings.PlayerId);
    }

    /// <summary>
    /// Verifies set-limits command metadata and settings.
    /// </summary>
    [Fact]
    public void SetLimitsCommandPreservesSettingsAndMetadata()
    {
        var settings = new SetLimitsSettings(1.5, 4, 512, 100000);
        var command = new SetLimitsCommand(settings);

        Assert.Equal("SetLimits", command.Mode);
        Assert.Equal(1, command.MessageVersion);
        Assert.Same(settings, command.Settings);
    }

    /// <summary>
    /// Verifies server-action command metadata and settings.
    /// </summary>
    [Fact]
    public void ServerActionCommandPreservesSettingsAndMetadata()
    {
        var settings = new ServerActionSettings(ServerActionType.Shutdown, ServerActionReason.Developer, "test");
        var command = new ServerActionCommand(settings);

        Assert.Equal("ServerAction", command.Mode);
        Assert.Equal(1, command.MessageVersion);
        Assert.Same(settings, command.Settings);
    }

    /// <summary>
    /// Verifies thumbnail command modes for different thumbnail types.
    /// </summary>
    /// <param name="type">The thumbnail command type.</param>
    /// <param name="expectedMode">The expected command mode.</param>
    [Theory]
    [InlineData(ThumbnailCommandType.TexturePack, "ExecuteScript")]
    [InlineData(ThumbnailCommandType.Avatar_R15_Action, "Thumbnail")]
    [InlineData(ThumbnailCommandType.Place, "Thumbnail")]
    public void ThumbnailCommandUsesModeForThumbnailType(ThumbnailCommandType type, string expectedMode)
    {
        var settings = new ThumbnailSettings(type, "arg");
        var command = new ThumbnailCommand(settings);

        Assert.Equal(expectedMode, command.Mode);
        Assert.Equal(1, command.MessageVersion);
        Assert.Same(settings, command.Settings);
    }

    /// <summary>
    /// Verifies game-server command metadata and settings.
    /// </summary>
    [Fact]
    public void GameServerCommandPreservesSettingsAndMetadata()
    {
        var settings = CreateGameServerSettings();
        var command = new GameServerCommand(settings);

        Assert.Equal("GameServer", command.Mode);
        Assert.Equal(1, command.MessageVersion);
        Assert.Same(settings, command.Settings);
    }

    /// <summary>
    /// Verifies execute-script game-server command metadata and settings.
    /// </summary>
    [Fact]
    public void ExecuteScriptGameServerCommandPreservesSettingsAndMetadata()
    {
        var settings = new ExecuteScriptGameServerSettings(
            "Test",
            new Dictionary<string, object>(),
            1,
            2,
            3,
            "signature",
            "game-code",
            "https://example.test",
            Guid.Parse("7b3f8a2e-3fe6-4bb7-8f3d-7f58a9bd57c4"),
            "127.0.0.1",
            4,
            100,
            12,
            8,
            "api-key",
            10,
            "place-access",
            5,
            6,
            "User",
            7,
            null,
            "https://example.test/place",
            null,
            1000
        );
        var command = new ExecuteScriptGameServerCommand(settings);

        Assert.Equal("ExecuteScript", command.Mode);
        Assert.Equal(1, command.MessageVersion);
        Assert.Same(settings, command.Settings);
    }

    /// <summary>
    /// Verifies embedded scripts can be loaded by name.
    /// </summary>
    [Fact]
    public void ScriptProviderReturnsEmbeddedScript()
    {
        var script = ScriptProvider.GetScript("Avatar_R15_Action");

        Assert.False(string.IsNullOrWhiteSpace(script));
    }

    /// <summary>
    /// Verifies empty script names are rejected.
    /// </summary>
    [Fact]
    public void ScriptProviderRejectsEmptyName()
    {
        Assert.Throws<ArgumentException>(() => ScriptProvider.GetScript(""));
        Assert.Throws<ArgumentException>(() => ScriptProvider.GetScript((string)null));
    }

    /// <summary>
    /// Verifies unknown script names are rejected.
    /// </summary>
    [Fact]
    public void ScriptProviderRejectsUnknownName()
    {
        Assert.Throws<InvalidOperationException>(() => ScriptProvider.GetScript("MissingScript"));
    }

    private static GameServerSettings CreateGameServerSettings()
        => new(
            1,
            2,
            3,
            "signature",
            "game-code",
            "https://example.test",
            Guid.Parse("7b3f8a2e-3fe6-4bb7-8f3d-7f58a9bd57c4"),
            "127.0.0.1",
            4,
            100,
            12,
            8,
            "api-key",
            10,
            "place-access",
            5,
            6,
            "User",
            7,
            null,
            "https://example.test/place",
            null,
            1000
        );
}
