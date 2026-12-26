namespace Grid.Client.Tests.Unit;

using System;
using System.Globalization;

using Xunit;

using Grid.Client;

/// <summary>
/// Tests Lua argument conversion and script construction helpers.
/// </summary>
public sealed class LuaTests
{
    /// <summary>
    /// Verifies script construction with empty arguments.
    /// </summary>
    [Fact]
    public void NewScriptCreatesScriptWithEmptyArguments()
    {
        var script = Lua.NewScript("Test", "return");

        Assert.Equal("Test", script.name);
        Assert.Equal("return", script.script);
        Assert.Empty(script.arguments);
    }

    /// <summary>
    /// Verifies supported argument types use invariant Lua values.
    /// </summary>
    [Fact]
    public void NewArgsConvertsSupportedTypes()
    {
        var previousCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var id = Guid.Parse("7b3f8a2e-3fe6-4bb7-8f3d-7f58a9bd57c4");
            var args = Lua.NewArgs(42, 3.5, "hello", true, null, id);

            Assert.Equal(LuaType.LUA_TNUMBER, args[0].type);
            Assert.Equal("42", args[0].value);
            Assert.Equal(LuaType.LUA_TNUMBER, args[1].type);
            Assert.Equal("3.5", args[1].value);
            Assert.Equal(LuaType.LUA_TSTRING, args[2].type);
            Assert.Equal("hello", args[2].value);
            Assert.Equal(LuaType.LUA_TBOOLEAN, args[3].type);
            Assert.Equal("true", args[3].value);
            Assert.Equal(LuaType.LUA_TNIL, args[4].type);
            Assert.Equal(LuaType.LUA_TSTRING, args[5].type);
            Assert.Equal(id.ToString(), args[5].value);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    /// <summary>
    /// Verifies nested Lua argument tables are preserved.
    /// </summary>
    [Fact]
    public void SetArgConvertsNestedLuaTable()
    {
        var args = Lua.NewArgs(Array.Empty<object>());
        var nested = Lua.NewArgs("nested", 7);

        Array.Resize(ref args, 1);
        args.SetArg(0, nested);

        Assert.Equal(LuaType.LUA_TTABLE, args[0].type);
        Assert.Same(nested, args[0].table);
    }

    /// <summary>
    /// Verifies unsupported argument types are rejected.
    /// </summary>
    [Fact]
    public void SetArgRejectsUnsupportedType()
    {
        var args = Lua.NewArgs(Array.Empty<object>());
        Array.Resize(ref args, 1);

        Assert.Throws<ArgumentException>(() => args.SetArg(0, new object()));
    }

    /// <summary>
    /// Verifies Lua values are converted back to raw values under a non-invariant culture.
    /// </summary>
    [Fact]
    public void GetValuesAndConvertLuaReturnRawValues()
    {
        var previousCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var args = Lua.NewArgs(12, 3.5, "test", false);

            var values = args.GetValues();

            Assert.Equal(12d, Assert.IsType<double>(values[0]));
            Assert.Equal(3.5d, Assert.IsType<double>(values[1]));
            Assert.Equal("test", values[2]);
            Assert.False(Assert.IsType<bool>(values[3]));
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    /// <summary>
    /// Verifies Lua values are formatted as a comma-separated string.
    /// </summary>
    [Fact]
    public void ToStringFormatsTableAndScalarValues()
    {
        var args = Lua.NewArgs("one", 2);

        Assert.Equal("one, 2", Lua.ToString(args));
    }

    /// <summary>
    /// Verifies the default empty script is initialized correctly.
    /// </summary>
    [Fact]
    public void EmptyScriptIsAValidScript()
    {
        Assert.Equal("EmptyScript", Lua.EmptyScript.name);
        Assert.Equal("return", Lua.EmptyScript.script);
        Assert.Empty(Lua.EmptyScript.arguments);
    }
}
