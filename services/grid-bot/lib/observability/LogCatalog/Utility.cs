namespace Grid.Bot.Observability;

using System;
using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>An exception upload completed. Attributes: outcome, exception_type.</summary>
    public static readonly EventId ExceptionUpload = new(1430, nameof(ExceptionUpload));
    /// <summary>A log file upload completed. Attributes: file_count, delete, outcome, exception_type.</summary>
    public static readonly EventId LogFileUpload = new(1431, nameof(LogFileUpload));
    /// <summary>A log file delete completed. Attributes: file_count, delete, outcome, exception_type.</summary>
    public static readonly EventId LogFileDelete = new(1432, nameof(LogFileDelete));
}
