namespace Grid.Bot.Commands.Tests.Unit.Modules.Unified;

using System.Collections.Generic;
using System.Linq;

using Xunit;

using Grid.Bot.UnifiedCommands.Public;
using Grid.Bot.Utility;

/// <summary>
/// Tests script execution correlation metadata.
/// </summary>
public sealed class ExecuteScriptScopeTests
{
    /// <summary>
    /// Verifies scope metadata contains only the execution identifier and optional hash.
    /// </summary>
    [Fact]
    public void CreateScriptScope_ContainsCorrelationMetadata()
    {
        var fields = ExecuteScript.CreateScriptScope("execution-123", "hash-456");

        Assert.Equal(
            new Dictionary<string, object>
            {
                ["script_execution_id"] = "execution-123",
                ["script_hash"] = "hash-456"
            },
            fields.ToDictionary(pair => pair.Key, pair => pair.Value)
        );
        Assert.DoesNotContain("return", string.Join(';', fields.Select(field => field.Value)));
    }

    /// <summary>
    /// Verifies the normalized script hash is stable and does not expose script contents.
    /// </summary>
    [Fact]
    public void GetScriptHash_IsStable()
    {
        const string script = "return 1";

        var first = ExecuteScript.GetScriptHash(script);
        var second = ExecuteScript.GetScriptHash(script);

        Assert.Equal(first, second);
        Assert.Equal(64, first.Length);
        Assert.DoesNotContain(script, first);
    }

}
