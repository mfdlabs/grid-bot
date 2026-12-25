namespace Grid.Bot.Observability;

using System;
using System.Collections.Generic;
using System.Linq;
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
    public static object RedactValue(string name, object value)
        => IsSensitiveName(name)
            ? "[REDACTED]"
            : value is string text ? RedactText(text) : value;

    /// <summary>
    /// Redacts credentials and bearer tokens embedded in text or URLs.
    /// </summary>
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
