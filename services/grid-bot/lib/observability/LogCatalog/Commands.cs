namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{

    /// <summary>A command was dispatched. Attributes: command, request_id.</summary>
    public static readonly EventId CommandDispatched = new(1300, nameof(CommandDispatched));

    /// <summary>A command completed. Attributes: command, outcome, duration_ms.</summary>
    public static readonly EventId CommandCompleted = new(1301, nameof(CommandCompleted));

    /// <summary>A command failed. Attributes: command, exception_type, duration_ms.</summary>
    public static readonly EventId CommandFailed = new(1302, nameof(CommandFailed));

    /// <summary>A command was denied. Attributes: command, reason.</summary>
    public static readonly EventId CommandDenied = new(1303, nameof(CommandDenied));
    /// <summary>Catalog event for <c>CommandExecuted</c>.</summary>
    public static readonly EventId CommandExecuted = new(1100, nameof(CommandExecuted));
    /// <summary>Catalog event for <c>CommandRejected</c>.</summary>
    public static readonly EventId CommandRejected = new(1102, nameof(CommandRejected));
    /// <summary>Catalog event for <c>MessageCommandFailed</c>.</summary>
    public static readonly EventId MessageCommandFailed = new(1103, nameof(MessageCommandFailed));
    /// <summary>Catalog event for <c>MessageCommandCompleted</c>.</summary>
    public static readonly EventId MessageCommandCompleted = new(1104, nameof(MessageCommandCompleted));
    /// <summary>A message command was rejected. Attributes: command, rejection_reason, duration_ms.</summary>
    public static readonly EventId MessageCommandRejected = new(1194, nameof(MessageCommandRejected));
}
