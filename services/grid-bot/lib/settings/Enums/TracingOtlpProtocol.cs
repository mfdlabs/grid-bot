namespace Grid.Bot;

/// <summary>
/// The protocol used to export traces and logs over OTLP.
/// </summary>
public enum TracingOtlpProtocol
{
    /// <summary>
    /// OTLP over gRPC, usually on port 4317.
    /// </summary>
    Grpc,

    /// <summary>
    /// OTLP over HTTP with protobuf encoding, usually on port 4318.
    /// </summary>
    HttpProtobuf,
}
