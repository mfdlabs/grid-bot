namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>Catalog event for <c>ExceptionUpload</c>.</summary>
    public static readonly EventId ExceptionUpload = new(1400, nameof(ExceptionUpload));
    /// <summary>Catalog event for <c>LogFileUpload</c>.</summary>
    public static readonly EventId LogFileUpload = new(1401, nameof(LogFileUpload));
    /// <summary>Catalog event for <c>LogFileDelete</c>.</summary>
    public static readonly EventId LogFileDelete = new(1402, nameof(LogFileDelete));
}
