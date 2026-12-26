namespace Grid.Bot.Observability;

using System;

using Microsoft.Extensions.Logging;

public static partial class LogEventCatalog
{
    /// <summary>Catalog event for <c>GrpcServerStarting</c>.</summary>
    public static readonly EventId GrpcServerStarting = new(1500, nameof(GrpcServerStarting));
    /// <summary>Catalog event for <c>GrpcServerStarted</c>.</summary>
    public static readonly EventId GrpcServerStarted = new(1501, nameof(GrpcServerStarted));
    /// <summary>Catalog event for <c>GrpcServerTlsConfigured</c>.</summary>
    public static readonly EventId GrpcServerTlsConfigured = new(1502, nameof(GrpcServerTlsConfigured));
    /// <summary>Catalog event for <c>GrpcServerTlsFallback</c>.</summary>
    public static readonly EventId GrpcServerTlsFallback = new(1503, nameof(GrpcServerTlsFallback));
    /// <summary>Catalog event for <c>GrpcServerFailed</c>.</summary>
    public static readonly EventId GrpcServerFailed = new(1504, nameof(GrpcServerFailed));
    /// <summary>Catalog event for <c>CheckHealthStarted</c>.</summary>
    public static readonly EventId CheckHealthStarted = new(1505, nameof(CheckHealthStarted));
    /// <summary>Catalog event for <c>CheckHealthCompleted</c>.</summary>
    public static readonly EventId CheckHealthCompleted = new(1506, nameof(CheckHealthCompleted));
    /// <summary>Catalog event for <c>CheckHealthFailed</c>.</summary>
    public static readonly EventId CheckHealthFailed = new(1507, nameof(CheckHealthFailed));
    /// <summary>Catalog event for <c>SetStatusStarted</c>.</summary>
    public static readonly EventId SetStatusStarted = new(1508, nameof(SetStatusStarted));
    /// <summary>Catalog event for <c>SetStatusCompleted</c>.</summary>
    public static readonly EventId SetStatusCompleted = new(1509, nameof(SetStatusCompleted));
    /// <summary>Catalog event for <c>SetStatusFailed</c>.</summary>
    public static readonly EventId SetStatusFailed = new(1510, nameof(SetStatusFailed));

    /// <summary>Gets the catalog event for a gRPC request lifecycle phase.</summary>
    /// <param name="method">The name of the gRPC method.</param>
    /// <param name="phase">The phase of the gRPC request lifecycle.</param>
    /// <returns>The catalog event corresponding to the specified gRPC method and phase.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the specified gRPC method and phase combination is unknown.</exception>
    public static EventId GrpcRequest(string method, string phase)
        => (method, phase) switch
        {
            ("CheckHealth", "Started") => CheckHealthStarted,
            ("CheckHealth", "Completed") => CheckHealthCompleted,
            ("CheckHealth", "Failed") => CheckHealthFailed,
            ("SetStatus", "Started") => SetStatusStarted,
            ("SetStatus", "Completed") => SetStatusCompleted,
            ("SetStatus", "Failed") => SetStatusFailed,
            _ => throw new ArgumentOutOfRangeException(nameof(method), $"Unknown gRPC event: {method}{phase}.")
        };
}
