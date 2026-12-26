using Docker.DotNet;

namespace Grid.ProcessManagement.Docker;

using System;
using System.Diagnostics;
using System.Threading.Tasks;

using Microsoft.Extensions.Logging;

/// <summary>
/// The base Docker operation.
/// </summary>
/// <typeparam name="TInput">Input parameters.</typeparam>
/// <typeparam name="TOutput">Output.</typeparam>
internal abstract class DockerOperationBase<TInput, TOutput>
{
    private readonly string _OperationName;
    private readonly LogLevel _LogLevel;

    protected readonly ILogger Logger;
    protected readonly IDockerClient DockerClient;

    /// <summary>
    /// Construct a new instance of <see cref="DockerOperationBase{TInput, TOutput}"/>
    /// </summary>
    /// <param name="logger">The <see cref="ILogger"/></param>
    /// <param name="dockerClient">The <see cref="IDockerClient"/></param>
    /// <param name="operationName">The name of the operation.</param>
    /// <param name="logLevel">The <see cref="LogLevel"/></param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="logger"/> cannot be null.
    /// - <paramref name="dockerClient"/> cannot be null.
    /// </exception>
    protected DockerOperationBase(
        ILogger logger,
        IDockerClient dockerClient,
        string operationName,
        LogLevel logLevel = LogLevel.Information
    )
    {
        _OperationName = operationName;
        _LogLevel = logLevel;

        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        DockerClient = dockerClient ?? throw new ArgumentNullException(nameof(dockerClient));
    }

    /// <summary>
    /// Execute the operation's actual action.
    /// </summary>
    /// <param name="input">The input.</param>
    /// <returns>Returns a success and output tuple.</returns>
    protected abstract Task<(bool success, TOutput output)> DoExecuteAsync(TInput input);

    /// <summary>
    /// Execute the operation.
    /// </summary>
    /// <param name="input">The input</param>
    /// <returns>The output.</returns>
    public async Task<TOutput> ExecuteAsync(TInput input)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var (success, output) = await DoExecuteAsync(input).ConfigureAwait(false);

            if (success)
            {
                LogSuccess(stopwatch);
                return output;
            }

            Logger.LogWarning(
                "Docker operation completed; operation={operation_name}, duration_ms={duration_ms}, outcome=unsuccessful",
                _OperationName,
                stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Docker operation failed; operation={operation_name}, duration_ms={duration_ms}, error_type={error_type}, outcome=exception",
                _OperationName,
                stopwatch.ElapsedMilliseconds,
                ex.GetType().Name);
        }

        return default;
    }

    private void LogSuccess(Stopwatch stopwatch)
    {
        if (_LogLevel == LogLevel.Debug)
        {
            Logger.LogDebug(
                "Docker operation completed; operation={operation_name}, duration_ms={duration_ms}, outcome=success",
                _OperationName,
                stopwatch.ElapsedMilliseconds);
            return;
        }

        Logger.LogInformation(
            "Docker operation completed; operation={operation_name}, duration_ms={duration_ms}, outcome=success",
            _OperationName,
            stopwatch.ElapsedMilliseconds);
    }

}
