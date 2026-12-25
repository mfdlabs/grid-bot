namespace Grid.Bot.Observability;

using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// Applies conservative redaction to values written to diagnostic logs.
/// </summary>
public static partial class LogRedaction
{
    private static readonly HashSet<string> SensitiveNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "authorization",
        "password",
        "secret",
        "token",
        "credential",
        "client_secret",
        "webhook",
        "webhook_url",
        "private_key",
        "access_key"
    };

    /// <summary>
    /// Redacts a structured value when its property name is sensitive.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <param name="value">The value of the property.</param>
    /// <returns>The redacted value if the name is sensitive; otherwise, the original value.</returns>
    public static object RedactValue(string name, object value)
        => IsSensitiveName(name)
            ? "[REDACTED]"
            : value is string text ? RedactText(text) : value;

    /// <summary>
    /// Redacts credentials and bearer tokens embedded in text or URLs.
    /// </summary>
    /// <param name="value">The text to redact.</param>
    /// <returns>The redacted text.</returns>
    public static string RedactText(string value)
    {
        if (string.IsNullOrEmpty(value))
            return value;

        value = BearerToken().Replace(value, "$1[REDACTED]");
        value = QuerySecret().Replace(value, "$1[REDACTED]");
        return UserInfo().Replace(value, "://[REDACTED]@");
    }

    /// <summary>
    /// Determines whether a structured property name commonly contains a secret.
    /// </summary>
    /// <param name="name">The name of the property.</param>
    /// <returns>True if the name is considered sensitive; otherwise, false.</returns>
    public static bool IsSensitiveName(string name)
        => !string.IsNullOrWhiteSpace(name)
            && SensitiveNames.Any(sensitive => name.Contains(sensitive, StringComparison.OrdinalIgnoreCase));

    [GeneratedRegex(@"(?i)\b(bearer\s+)[^\s,;]+")]
    private static partial Regex BearerToken();

    [GeneratedRegex(@"(?i)([?&](?:token|secret|password|key|credential)=)[^&#\s]+")]
    private static partial Regex QuerySecret();

    [GeneratedRegex(@"(?i)(://)([^/@\s]+)@")]
    private static partial Regex UserInfo();
}
