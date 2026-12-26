namespace Grid.Bot.UnifiedCommands.Public;

using System;
using System.IO;
using System.Xml;
using System.Linq;
using System.Text;
using System.Net.Http;
using System.Reflection;
using System.Diagnostics;
using System.ServiceModel;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Diagnostics.CodeAnalysis;

using Discord;
using Discord.Commands;
using Discord.WebSocket;
using Discord.Interactions;

using Loretta.CodeAnalysis;
using Loretta.CodeAnalysis.Lua;

using Newtonsoft.Json;

using Prometheus;

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

using Grid.Bot.Metrics;
using Grid.Bot.Telemetry;

using Utility;
using Commands;
using Extensions;

using Grid.Client;
using Grid.Commands;
using Grid.ProcessManagement;

using ClientJob = Client.Job;
using Job = ProcessManagement.Core.Job;

using TextCommandSummary = Discord.Commands.SummaryAttribute;
using InteractionGroup = Discord.Interactions.GroupAttribute;
using InteractionSummary = Discord.Interactions.SummaryAttribute;

using TextCommandModuleBase = Discord.Commands.ModuleBase;
using InteractionModuleBase = Discord.Interactions.InteractionModuleBase;


/// <summary>
/// Execute scripts within the Grid environment.
/// </summary>
public partial class ExecuteScript
{
    /// <summary>
    /// Represents the metadata returned by the lua-vm script.
    /// </summary>
    private struct ReturnMetadata
    {
        /// <summary>
        /// Is the script a success?
        /// </summary>
        [JsonProperty("success")]
        public bool Success;

        /// <summary>
        /// The total execution time.
        /// </summary>
        [JsonProperty("execution_time")]
        public double ExecutionTime;

        /// <summary>
        /// The optional error message.
        /// </summary>
        [JsonProperty("error_message")]
        public string ErrorMessage;

        /// <summary>
        /// The optional logs.
        /// </summary>
        [JsonProperty("logs")]
#pragma warning disable CS0649 // Field is never assigned to, and will always have its default value
        public string Logs;
#pragma warning restore CS0649 // Field is never assigned to, and will always have its default value
    }


    /// <summary>
    /// Holds the outcome of a script execution for metrics. Returns that happen before the script runs are user errors.
    /// </summary>
    private sealed class ExecutionRecord
    {
        public string Outcome { get; set; } = MetricOutcomes.UserError;
        public string Source { get; }
        public string ContextType { get; }
        public string ScriptExecutionId { get; } = Guid.NewGuid().ToString("N");
        public string RejectionReason { get; set; }
        public string ScriptHash { get; set; }
        public Exception Exception { get; set; }
        public IDisposable ScriptScope { get; set; }

        public ExecutionRecord(string source, string contextType)
        {
            Source = source;
            ContextType = contextType;
        }
    }

    #region Metrics

    private static readonly Gauge _scriptLoggingTotalScriptHashes = GridBotMetrics.Scripts.LoggedHashes;
    private static readonly Counter _scriptLoggingTotalScriptsLogged = GridBotMetrics.Scripts.Logged;
    private static readonly Counter _scriptLoggingTotalExistingScriptsLogged = GridBotMetrics.Scripts.LoggedDuplicates;

    #endregion

    private const int _maxErrorLength = EmbedBuilder.MaxDescriptionLength - 8;
    private const int _maxResultLength = EmbedFieldBuilder.MaxFieldValueLength - 8;


    private readonly ILogger<ExecuteScript> _structuredLogger;

    private readonly IOptionsMonitor<GridOptions> _gridOptions;

    private readonly IOptionsMonitor<ScriptsOptions> _scriptsOptions;
    private readonly ISettingsWriter _settingsWriter;

    private readonly IRateLimiterRegistry _rateLimiterRegistry;
    private readonly IBacktraceUtility _backtraceUtility;
    private readonly IJobManager _jobManager;
    private readonly IAdminUtility _adminUtility;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IDiscordWebhookAlertManager _discordWebhookAlertManager;
    private readonly IGridServerFileHelper _gridServerFileHelper;

    private readonly ConcurrentBag<string> _scriptHashes = [];

    private const string _ErrorConvertingToJson = "Can't convert to JSON";

    private static readonly string _luaVM;
    private static readonly Assembly _assembly = Assembly.GetExecutingAssembly();
    private const string _luaVmResource = "Grid.Bot.Resources.LuaVMTemplate.lua";

    private ScriptsOptions _scriptsSettings => _scriptsOptions.CurrentValue;
    private GridOptions _gridSettings => _gridOptions.CurrentValue;

    static ExecuteScript()
    {
        using var stream = _assembly.GetManifestResourceStream(_luaVmResource);
        using var reader = new StreamReader(stream);

        _luaVM = FixFormatString(reader.ReadToEnd());

        static string FixFormatString(string input)
        {
            input = input.Replace("{", "{{");
            input = input.Replace("}", "}}");

            input = FormatPartRegex().Replace(input, (m) => { return $"{{{m.Groups[1]}}}"; });

            return input;
        }
    }

    /// <summary>
    /// Construct a new instance of <see cref="ExecuteScript"/>.
    /// </summary>
    /// <param name="structuredLogger">The structured lifecycle logger.</param>
    /// <param name="gridOptions">The <see cref="GridOptions"/>.</param>
    /// <param name="scriptsOptions">The <see cref="ScriptsOptions"/>.</param>
    /// <param name="rateLimiterRegistry">The <see cref="IRateLimiterRegistry"/>.</param>
    /// <param name="backtraceUtility">The <see cref="IBacktraceUtility"/>.</param>
    /// <param name="jobManager">The <see cref="IJobManager"/>.</param>
    /// <param name="adminUtility">The <see cref="IAdminUtility"/>.</param>
    /// <param name="httpClientFactory">The <see cref="IHttpClientFactory"/> to use.</param>
    /// <param name="discordWebhookAlertManager">The <see cref="IDiscordWebhookAlertManager"/>.</param>
    /// <param name="gridServerFileHelper">The <see cref="IGridServerFileHelper"/>.</param>
    /// <param name="settingsWriter">The <see cref="ISettingsWriter"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="structuredLogger"/> cannot be null.
    /// - <paramref name="gridOptions"/> cannot be null.
    /// - <paramref name="scriptsOptions"/> cannot be null.
    /// - <paramref name="rateLimiterRegistry"/> cannot be null.
    /// - <paramref name="backtraceUtility"/> cannot be null.
    /// - <paramref name="jobManager"/> cannot be null.
    /// - <paramref name="adminUtility"/> cannot be null.
    /// - <paramref name="httpClientFactory"/> cannot be null.
    /// - <paramref name="discordWebhookAlertManager"/> cannot be null.
    /// - <paramref name="gridServerFileHelper"/> cannot be null.
    /// - <paramref name="settingsWriter"/> cannot be null.
    /// </exception>
    public ExecuteScript(
        ILogger<ExecuteScript> structuredLogger,
        IOptionsMonitor<GridOptions> gridOptions,
        IOptionsMonitor<ScriptsOptions> scriptsOptions,
        IRateLimiterRegistry rateLimiterRegistry,
        IBacktraceUtility backtraceUtility,
        IJobManager jobManager,
        IAdminUtility adminUtility,
        IHttpClientFactory httpClientFactory,
        IDiscordWebhookAlertManager discordWebhookAlertManager,
        IGridServerFileHelper gridServerFileHelper,
        ISettingsWriter settingsWriter
    )
    {
        _structuredLogger = structuredLogger ?? throw new ArgumentNullException(nameof(structuredLogger));
        _gridOptions = gridOptions ?? throw new ArgumentNullException(nameof(gridOptions));
        _scriptsOptions = scriptsOptions ?? throw new ArgumentNullException(nameof(scriptsOptions));
        _rateLimiterRegistry = rateLimiterRegistry ?? throw new ArgumentNullException(nameof(rateLimiterRegistry));
        _backtraceUtility = backtraceUtility ?? throw new ArgumentNullException(nameof(backtraceUtility));
        _jobManager = jobManager ?? throw new ArgumentNullException(nameof(jobManager));
        _adminUtility = adminUtility ?? throw new ArgumentNullException(nameof(adminUtility));
        _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
        _discordWebhookAlertManager = discordWebhookAlertManager ?? throw new ArgumentNullException(nameof(discordWebhookAlertManager));
        _gridServerFileHelper = gridServerFileHelper ?? throw new ArgumentNullException(nameof(gridServerFileHelper));
        _settingsWriter = settingsWriter ?? throw new ArgumentNullException(nameof(settingsWriter));

        foreach (var hash in _scriptsSettings.LoggedScriptHashes)
            _scriptHashes.Add(hash);

        _scriptLoggingTotalScriptHashes.Set(_scriptHashes.Count);

        Task.Factory.StartNew(PersistLoggedScriptHashesThread, TaskCreationOptions.LongRunning);
    }

    private void PersistLoggedScriptHashesThread()
    {
        while (true)
        {
            Task.Delay(_scriptsSettings.LoggedScriptHashesPersistInterval).Wait();

            if (_scriptsSettings.LoggedScriptHashes.SequenceEqual(_scriptHashes)) continue;

            try
            {
                _settingsWriter.SetAsync(
                    ScriptsOptions.SectionName,
                    nameof(ScriptsOptions.LoggedScriptHashes),
                    string.Join(',', _scriptHashes)
                ).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _structuredLogger.LogWarning("Failed to persist logged script hashes: {error_message}", ex.Message);
            }
        }
    }

    private static string GetCodeBlockContents(string s)
    {
        var match = CodeBlockRegex().Match(s);

        if (match != null && match.Groups.Count == 3)
        {
            if (!s.Contains($"```{match.Groups[1].Value}\n"))
                return $"{match.Groups[1].Value} {match.Groups[2].Value}";

            return match.Groups[2].Value;
        }

        return s.Replace("`", ""); // Return the value here again?
    }

    private static string EscapeQuotes(string s) => QuotesRegex().Replace(s, "\"");

    private static bool ContainsUnicode(string s) => s.Any(c => c > 255);

    private (string, MemoryStream) DetermineDescription(string input, string fileName)
    {
        if (string.IsNullOrEmpty(input)) return (null, null);

        // Check if the input matches grid syntax error
        if (GridSyntaxErrorRegex().IsMatch(input))
        {
            GridBotMetrics.Scripts.SyntaxErrors.WithLabels(MetricLabelValues.SyntaxErrorContext.GridServerMetadata).Inc();

            var match = GridSyntaxErrorRegex().Match(input);
            var line = match.Groups[1].Value;
            var error = match.Groups[2].Value;

            input = $"Line {line}: {error}";
        }

        // Replace backticks with escaped backticks
        input = input.Replace("`", "\\`");

        if (input.Length > _maxErrorLength)
        {
            var maxSize = _scriptsSettings.ScriptExecutionMaxFileSizeKb;

            if (input.Length / 1000 > maxSize)
            {
                GridBotMetrics.Scripts.OversizedResults.Inc();

                return ($"The output cannot be larger than {maxSize} KiB", null);
            }

            GridBotMetrics.Scripts.ResultsViaFile.Inc();

            return (fileName, new MemoryStream(Encoding.UTF8.GetBytes(input)));
        }

        return (input, null);
    }

    private (string, MemoryStream) DetermineResult(string input, string fileName)
    {
        if (string.IsNullOrEmpty(input)) return (null, null);

        // Replace backticks with escaped backticks
        input = input.Replace("`", "\\`");

        if (input.Length > _maxResultLength)
        {
            var maxSize = _scriptsSettings.ScriptExecutionMaxResultSizeKb;

            if (input.Length / 1000 > maxSize)
            {
                GridBotMetrics.Scripts.OversizedResults.Inc();

                return ($"The result cannot be larger than {maxSize} KiB", null);
            }

            GridBotMetrics.Scripts.ResultsViaFile.Inc();

            return (fileName, new MemoryStream(Encoding.UTF8.GetBytes(input)));
        }

        return (input, null);
    }

    private async Task LuaErrorAsync(IUnifiedCommandContext context, string error)
        => await HandleResponseAsync(context, null, new() { ErrorMessage = error, ExecutionTime = 0, Success = false });

    private async Task HandleResponseAsync(IUnifiedCommandContext context, string result, ReturnMetadata metadata)
    {
        var builder = new EmbedBuilder()
            .WithTitle(
                metadata.Success
                    ? "Lua Success"
                    : "Lua Error"
            )
            .WithAuthor(context.User)
            .WithCurrentTimestamp();

        if (metadata.Success)
        {
            builder.WithColor(Color.Green);
        }
        else
        {
            builder.WithColor(Color.Red);
        }

        var id = context.Message?.Id.ToString() ?? context.Interaction?.Id.ToString();

        var (fileNameOrOutput, outputFile) = DetermineDescription(
            metadata.Logs,
            id + "-output.txt"
        );

        if (outputFile == null && !string.IsNullOrEmpty(fileNameOrOutput))
            builder.WithDescription($"```\n{fileNameOrOutput}\n```");

        var (fileNameOrResult, resultFile) = DetermineResult(
            metadata.Success
                ? result
                : metadata.ErrorMessage,
            id + "-result.txt"
        );

        if (resultFile == null && !string.IsNullOrEmpty(fileNameOrResult))
            builder.AddField("Result", $"```\n{fileNameOrResult}\n```");

        builder.AddField("Execution Time", $"{metadata.ExecutionTime:f5}s");

        GridBotMetrics.Scripts.RunDuration.Observe(metadata.ExecutionTime);

        var attachments = new List<FileAttachment>();
        if (outputFile != null)
            attachments.Add(new(outputFile, fileNameOrOutput));

        if (resultFile != null)
            attachments.Add(new(resultFile, fileNameOrResult));

        var text = metadata.Success
            ? string.IsNullOrEmpty(result)
                ? "Executed script with no return!"
                : null
            : "An error occured while executing your script:";

        if (attachments.Count > 0)
            await context.RespondWithFilesAsync(
                attachments,
                text,
                embed: builder.Build()
            );
        else
            await context.RespondAsync(
                text,
                embed: builder.Build()
            );
    }

    private static async Task<bool> ParseLuaAsync(IUnifiedCommandContext context, string input)
    {
        var options = new LuaParseOptions(LuaSyntaxOptions.Roblox);
        var syntaxTree = LuaSyntaxTree.ParseText(input, options);

        var diagnostics = syntaxTree.GetDiagnostics();
        var errors = diagnostics.Where(diag => diag.Severity == DiagnosticSeverity.Error);

        if (errors.Any())
        {
            GridBotMetrics.Scripts.SyntaxErrors.WithLabels(MetricLabelValues.SyntaxErrorContext.PreParser).Inc();

            var errorString = string.Join("\n", errors.Select(err => err.ToString()));

            if (errorString.Length > _maxErrorLength)
            {
                var remaining = errorString.Length - _maxErrorLength;
                var remainingString = $"\n({remaining} characters remaining...)";

                errorString = string.Concat(errorString.AsSpan(0, _maxErrorLength - remainingString.Length), remainingString);
            }

            var embed = new EmbedBuilder()
                .WithTitle("Lua Error")
                .WithAuthor(context.User)
                .WithCurrentTimestamp()
                .WithColor(Color.Red)
                .WithDescription($"```\n{errorString}\n```")
                .Build();

            await context.RespondAsync("There was a Luau syntax error in your script:", embed: embed).ConfigureAwait(false);

            return false;
        }

        return true;
    }

    private (string result, ReturnMetadata metadata) ParseResultFromGridServer(IEnumerable<LuaValue> result)
    {
        if (result.Count() == 1)
        {
            // Legacy case, where LuaVM is not enabled.

            var mockMetadata = new ReturnMetadata();
            mockMetadata.Success = true;

            return ((string)Lua.ConvertLua(result.First()), mockMetadata);
        }

        return (
            (string)Lua.ConvertLua(result.FirstOrDefault()),
            JsonConvert.DeserializeObject<ReturnMetadata>((string)Lua.ConvertLua(result.ElementAtOrDefault(1)))
        );
    }

    private async Task AlertForSystem(IUnifiedCommandContext context, string script, string originalScript, string scriptId, string scriptName, Exception ex)
    {
        _backtraceUtility.UploadException(ex);

        var userInfo = context.User.ToString();
        var guildInfo = context.Guild?.ToString() ?? "DMs";
        var channelInfo = context.Channel?.ToString();

        // Script & original script in attachments
        var scriptAttachment = new FileAttachment(new MemoryStream(Encoding.ASCII.GetBytes(script)), "script.lua");
        var originalScriptAttachment = new FileAttachment(new MemoryStream(Encoding.ASCII.GetBytes(originalScript)), "original-script.lua");

        var content = $"""
            **User:** {userInfo}
            **Guild:** {guildInfo}
            **Channel:** {channelInfo}
            **Script ID:** {scriptId}
            **Script Name:** {scriptName}

            The script execution failed with the following error:
            ```{ex.Message}```
            """;

        await _discordWebhookAlertManager.SendAlertAsync(
            "Script Execution Fault",
            content,
            Color.Red,
            [scriptAttachment, originalScriptAttachment]
        );
    }

    private async Task LogScriptAsync(string script, IUnifiedCommandContext context, ExecutionRecord record)
    {
        if (string.IsNullOrWhiteSpace(script)) throw new ArgumentException("Value cannot be null or whitespace.", nameof(script));
        ArgumentNullException.ThrowIfNull(context, nameof(context));

        if (Random.Shared.Next() % 100 > _scriptsSettings.ScriptLoggingPercentage) return;

        string userInfo;
        string guildInfo;
        string channelInfo;

        if (context.IsInteraction)
        {
            if (context.Interaction is not SocketInteraction interaction) return;

            // username based off machine info
            userInfo = context.User.ToString();
            guildInfo = (await interaction.GetGuildAsync(context.Client))?.ToString() ?? "DMs";
            channelInfo = interaction.GetChannelAsString();

            _scriptLoggingTotalScriptsLogged.WithLabels(MetricLabelValues.LogSource.Interaction).Inc();
        }
        else
        {
            if (context.Message is not SocketUserMessage message) return;

            // username based off machine info
            userInfo = context.User.ToString();
            guildInfo = context.Guild?.Id.ToString() ?? "DMs";
            channelInfo = message.Channel?.ToString();

            _scriptLoggingTotalScriptsLogged.WithLabels(MetricLabelValues.LogSource.Command).Inc();
        }


        var username = Environment.MachineName;

        // Get a SHA256 hash of the script (hex)
        var scriptHash = record.ScriptHash ??= GetScriptHash(script);
        var content = $"""
                **User:** {userInfo}
                **Guild:** {guildInfo}
                **Channel:** {channelInfo}
                **Script Hash:** {scriptHash}
                """;

        using var client = _httpClientFactory.CreateClient();

        var url = _scriptsSettings.ScriptLoggingDiscordWebhookUrl;


        if (_scriptHashes.Contains(scriptHash))
        {
            _scriptLoggingTotalExistingScriptsLogged.Inc();

            // Just log the hash
            content += "\n\n**Script already logged**";

            var existsPayload = new
            {
                username,
                content
            };

            var existsJson = JsonConvert.SerializeObject(existsPayload);

            await client.PostAsync(url, new StringContent(existsJson, Encoding.UTF8, "application/json"));

            return;
        }

        var payload = new
        {
            username,
            content = string.Empty,
            embeds = new[]
            {
                new
                {
                    title = "User information",
                    description = content,
                    color = Color.Green.RawValue,
                    timestamp = DateTime.UtcNow.ToString("o")
                }
            }
        };

        var multipartContent = new MultipartFormDataContent();

        var json = JsonConvert.SerializeObject(payload);

        multipartContent.Add(new StringContent(json, Encoding.UTF8, "application/json"), "payload_json");
        multipartContent.Add(new StringContent(script, Encoding.UTF8, "text/plain"), $"{scriptHash}.lua", $"{scriptHash}.lua");

        await client.PostAsync(url, multipartContent);

        // Add the hash to the list of logged hashes
        _scriptHashes.Add(scriptHash);
        _scriptLoggingTotalScriptHashes.Inc();
    }

    /// <summary>
    /// Executes before the executeScript command is processed, checking for admin status and flood control.
    /// </summary>
    /// <param name="context">The context of the unified command.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    /// <exception cref="ApplicationException">
    /// - Thrown when the user is blocked by the global flood checker.
    /// - Thrown when the user is blocked by the per-user flood checker.
    /// </exception>
    public Task BeforeExecuteAsync(IUnifiedCommandContext context)
    {
        if (!_adminUtility.UserIsAdmin(context.User))
        {
            switch (_rateLimiterRegistry.TryAcquireScriptExecution(context.User.Id))
            {
                case RateLimitScope.Global:
                    GridBotMetrics.Requests.FloodCheckRejections.WithLabels(MetricLabelValues.Feature.Script, MetricLabelValues.FloodScope.Global).Inc();
                    GridBotMetrics.Scripts.Executions.WithLabels(MetricOutcomes.Rejected).Inc();
                    LogRejected(
                        _structuredLogger,
                        GetSource(context),
                        GetContextType(context),
                        "global_rate_limit",
                        TimeSpan.Zero);

                    return Task.FromException(new ApplicationException("Too many people are using this command at once, please wait a few moments and try again."));
                case RateLimitScope.PerUser:
                    GridBotMetrics.Requests.FloodCheckRejections.WithLabels(MetricLabelValues.Feature.Script, MetricLabelValues.FloodScope.PerUser).Inc();
                    GridBotMetrics.Scripts.Executions.WithLabels(MetricOutcomes.Rejected).Inc();
                    LogRejected(
                        _structuredLogger,
                        GetSource(context),
                        GetContextType(context),
                        "per_user_rate_limit",
                        TimeSpan.Zero);

                    return Task.FromException(new ApplicationException("You are sending execute commands too quickly, please wait a few moments and try again."));
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Execute a script via raw text.
    /// </summary>
    /// <param name="context">The unified command context.</param>
    /// <param name="file">The file attachment containing the script, if any.</param>
    /// <param name="script">The script to execute.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="Exception">Rethrows any exception encountered during script execution.</exception>
    public async Task DoExecuteScriptAsync(IUnifiedCommandContext context, IAttachment file = null, string script = "")
    {
        var record = new ExecutionRecord(GetSource(context), GetContextType(context));
        var stopwatch = Stopwatch.StartNew();

        using var inFlight = GridBotMetrics.Scripts.InFlight.TrackInProgress();
        using var activity = GridBotTelemetry.Source.StartActivity(GridBotTelemetry.Spans.Script);
        using var executionScope = _structuredLogger.BeginScope(CreateScriptScope(record.ScriptExecutionId));

        activity?.SetTag(GridBotTelemetry.Tags.ScriptExecutionId, record.ScriptExecutionId);

        try
        {
            await DoExecuteScriptCoreAsync(context, file, script, record).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            record.Outcome = MetricOutcomes.Exception;
            record.Exception = exception;

            throw;
        }
        finally
        {
            activity.SetOutcome(record.Outcome);

            GridBotMetrics.Scripts.Executions.WithLabels(record.Outcome).Inc();
            GridBotMetrics.Scripts.Duration.WithLabels(record.Outcome).Observe(stopwatch.Elapsed.TotalSeconds);

            try
            {
                if (record.Exception is not null)
                {
                    LogFailed(_structuredLogger, record, stopwatch.Elapsed);
                }
                else if (record.RejectionReason is not null)
                {
                    LogRejected(_structuredLogger, record, stopwatch.Elapsed);
                }
                else
                {
                    LogCompleted(_structuredLogger, record, stopwatch.Elapsed);
                }
            }
            finally
            {
                record.ScriptScope?.Dispose();
            }
        }
    }

    private async Task DoExecuteScriptCoreAsync(IUnifiedCommandContext context, IAttachment file, string script, ExecutionRecord record)
    {
        if (string.IsNullOrWhiteSpace(script))
        {
            if (file is null)
            {
                record.RejectionReason = "missing_input";
                await context.RespondAsync("The command must include text or a file attachment!").ConfigureAwait(false);

                return;
            }

            if (!file.Filename.EndsWith(".lua"))
            {
                record.RejectionReason = "invalid_file_extension";
                await context.RespondAsync("The file must be a .lua file.").ConfigureAwait(false);

                return;
            }

            var maxSize = _scriptsSettings.ScriptExecutionMaxFileSizeKb;

            if (file.Size / 1000 > maxSize)
            {
                record.RejectionReason = "file_too_large";
                await context.RespondAsync($"The input attachment ({file.Filename}) cannot be larger than {maxSize} KiB!").ConfigureAwait(false);

                return;
            }

            GridBotMetrics.Scripts.FromFiles.Inc();

            script = await file.GetAttachmentContentsAscii();
        }

        script = GetCodeBlockContents(script);

        if (string.IsNullOrEmpty(script))
        {
            record.RejectionReason = "no_content";
            GridBotMetrics.Scripts.RejectedInputs.WithLabels(MetricLabelValues.ScriptRejectedInput.NoContent).Inc();

            await LuaErrorAsync(context, "There must be content within a code block!");

            return;
        }

        script = EscapeQuotes(script);

        var originalScript = script;
        record.ScriptHash = GetScriptHash(script);
        record.ScriptScope = _structuredLogger.BeginScope(CreateScriptScope(record.ScriptExecutionId, record.ScriptHash));
        Activity.Current?.SetTag(GridBotTelemetry.Tags.ScriptHash, record.ScriptHash);

        await GridBotTelemetry.RunAsync(GridBotTelemetry.Spans.ScriptLog, () => LogScriptAsync(script, context, record));

        if (ContainsUnicode(script))
        {
            record.RejectionReason = "unicode";
            GridBotMetrics.Scripts.RejectedInputs.WithLabels(MetricLabelValues.ScriptRejectedInput.Unicode).Inc();

            await LuaErrorAsync(context, "Scripts can only contain ASCII characters!");

            return;
        }

        if (!await ParseLuaAsync(context, script))
        {
            record.RejectionReason = "syntax_error";
            return;
        }

        var scriptId = Guid.NewGuid().ToString();
        var filesafeScriptId = scriptId.Replace("-", "");
        var scriptName = OperatingSystem.IsWindowsVersionAtLeast(5, 1, 2600)
            ? _gridServerFileHelper.GetGridServerScriptPath(filesafeScriptId)
            : Path.Combine(
                _gridSettings.GridServerSharedDirectoryInternalScripts,
                "scripts",
                filesafeScriptId + ".lua"
            );

        if (_scriptsSettings.LuaVMEnabled) // Disable if pre-luau, or wait for the file to be updated to support pre-luau
        {
            GridBotMetrics.Scripts.UsingLuaVm.Inc();

            script = string.Format(_luaVM, script);
        }

#if !PRE_JSON_EXECUTION
        // isAdmin allows a bypass of disabled methods and virtualized globals
        var settings = new ExecuteScriptSettings(filesafeScriptId, new Dictionary<string, object>() { { "is_admin", _adminUtility.UserIsAdmin(context.User) } });
        var gserverCommand = new ExecuteScriptCommand(settings);
#else
        var gserverCommand = Lua.NewScript(
            scriptId,
            script,
            new Dictionary<string, object>() { { "is_admin", _adminUtility.UserIsAdmin(Context.User) } }
        );
#endif


        var gridJob = new ClientJob() { id = scriptId, expirationInSeconds = _gridSettings.ScriptExecutionJobMaxTimeout.TotalSeconds };
        var job = new Job(Guid.NewGuid().ToString());

        var sw = Stopwatch.StartNew();

        try
        {
            var (soap, _, rejectionReason) = _jobManager.NewJob(job, _gridSettings.ScriptExecutionJobMaxTimeout.TotalSeconds, true);

            if (rejectionReason != null)
            {
                record.Outcome = MetricOutcomes.Rejected;
                record.RejectionReason = rejectionReason.ToString();

                _structuredLogger.LogError("The job was rejected: {rejection_reason}", rejectionReason);

                await context.RespondAsync("Internal error, please try again later.").ConfigureAwait(false);

                return;
            }

            using (soap)
            {

#if !PRE_JSON_EXECUTION
                File.WriteAllText(scriptName, script, Encoding.ASCII);
#endif

                var serverResult = GridBotTelemetry.Run(
                    GridBotTelemetry.Spans.GridSoapExecute,
                    () => soap.BatchJobEx(gridJob, gserverCommand),
                    ActivityKind.Client
                );

                Task.Run(() => _jobManager.CloseJob(job, true));

                var (newResult, metadata) = ParseResultFromGridServer(serverResult);

                record.Outcome = metadata.Success ? MetricOutcomes.Success : MetricOutcomes.UserError;

                await HandleResponseAsync(context, newResult, metadata);
            }
        }
        catch (Exception ex)
        {
            sw.Stop();

            Task.Run(() => _jobManager.CloseJob(job, false));

            if (ex is FaultException)
            {
                var message = ex.Message;
                if (GridSyntaxErrorRegex().IsMatch(message))
                {
                    GridBotMetrics.Scripts.SyntaxErrors.WithLabels(MetricLabelValues.SyntaxErrorContext.GridServerFault).Inc();

                    var match = GridSyntaxErrorRegex().Match(message);
                    var line = match.Groups[1].Value;
                    var error = match.Groups[2].Value;

                    // We need to subtract the lines that the template adds (otherwise for one liners it will appear to be on line like 500 and something)
                    if (_scriptsSettings.LuaVMEnabled)
                    {
                        const string _marker = "{0}";

                        var templateLines = _luaVM.Split('\n');

                        var lineIndex = Array.FindIndex(templateLines, line => line.StartsWith(_marker));

                        if (lineIndex != -1)
                            line = (int.Parse(line) - lineIndex).ToString();
                    }

                    await LuaErrorAsync(context, $"Line {line}: {error}");

                    return;
                }

                if (message.Contains(_ErrorConvertingToJson))
                {
                    GridBotMetrics.Scripts.ResultErrors.WithLabels(MetricLabelValues.ScriptResultError.NonJsonSerializable).Inc();

                    await LuaErrorAsync(context, "The script returned a value that could not be converted to JSON.");

                    return;
                }
            }

            // If ex.InnerException.InnerException is a XmlException, it's likely that the script returned invalid ASCII characters.
            // Catch this and alert the user (only in the case of ex is CommunicationException, ex.InnerException is InvalidOperationException and ex.InnerException.InnerException is XmlException)
            if (ex is CommunicationException && ex.InnerException is InvalidOperationException && ex.InnerException.InnerException is XmlException)
            {
                GridBotMetrics.Scripts.ResultErrors.WithLabels(MetricLabelValues.ScriptResultError.NonAscii).Inc();

                await LuaErrorAsync(context, "The script returned invalid ASCII characters.");

                return;
            }

            if (ex is TimeoutException)
            {
                record.Outcome = MetricOutcomes.Timeout;

                await HandleResponseAsync(context, null, new() { ErrorMessage = "script exceeded timeout", ExecutionTime = sw.Elapsed.TotalSeconds, Success = false });

                return;
            }

            GridBotMetrics.Scripts.UnexpectedExceptions.WithLabels(ex.GetType().ToString()).Inc();

            record.Outcome = MetricOutcomes.Exception;
            record.Exception = ex;

            if (ex is not Discord.Net.HttpException)
                await AlertForSystem(context, script, originalScript, scriptId, scriptName, ex);

            throw;
        }
        finally
        {
            sw.Stop();

#if !PRE_JSON_EXECUTION
            try
            {
                _structuredLogger.LogDebug(
                    "Trying delete the script '{0}' at path '{1}'",
                    scriptId,
                    scriptName
                );
                File.Delete(scriptName);
            }
            catch (Exception ex)
            {
                _backtraceUtility.UploadException(ex);

                _structuredLogger.LogWarning(
                    "Failed to delete the user script '{0}' because '{1}'",
                    scriptName,
                    ex.Message
                );
            }
#endif
        }
    }

    internal static string GetSource(IUnifiedCommandContext context)
        => context?.IsInteraction == true ? "interaction" : "command";

    internal static string GetContextType(IUnifiedCommandContext context)
        => context?.GetType().Name ?? "null";

    internal static string GetScriptHash(string script)
        => string.Join("", SHA256.HashData(Encoding.UTF8.GetBytes(script)).Select(b => b.ToString("x2")));

    internal static List<KeyValuePair<string, object>> CreateScriptScope(string scriptExecutionId, string scriptHash = null)
    {
        var fields = new List<KeyValuePair<string, object>>
        {
            new("script_execution_id", scriptExecutionId)
        };

        if (!string.IsNullOrEmpty(scriptHash))
            fields.Add(new("script_hash", scriptHash));

        return fields;
    }

    internal static void LogRejected(
        ILogger logger,
        string source,
        string contextType,
        string rejectionReason,
        TimeSpan duration,
        string scriptHash = null)
    {
        var fields = CreateLifecycleFields(MetricOutcomes.Rejected, source, contextType, duration, scriptHash);
        fields.Add(new("rejection_reason", rejectionReason));

        logger.Log(
            LogLevel.Warning,
            Grid.Bot.Observability.LogEventCatalog.ScriptRejected,
            fields,
            null,
            static (_, _) => "Script rejected");
    }

    private static void LogRejected(
        ILogger logger,
        ExecutionRecord record,
        TimeSpan duration)
        => LogRejected(logger, record.Source, record.ContextType, record.RejectionReason, duration, record.ScriptHash);

    internal static void LogFailed(
        ILogger logger,
        string source,
        string contextType,
        string outcome,
        TimeSpan duration,
        Exception exception,
        string scriptHash = null)
    {
        logger.Log(
            LogLevel.Error,
            Grid.Bot.Observability.LogEventCatalog.ScriptFailed,
            CreateLifecycleFields(outcome, source, contextType, duration, scriptHash),
            exception,
            static (_, _) => "Script failed");
    }

    private static void LogFailed(
        ILogger logger,
        ExecutionRecord record,
        TimeSpan duration)
        => LogFailed(logger, record.Source, record.ContextType, record.Outcome, duration, record.Exception, record.ScriptHash);

    internal static void LogCompleted(
        ILogger logger,
        string source,
        string contextType,
        string outcome,
        TimeSpan duration,
        string scriptHash = null)
    {
        logger.Log(
            LogLevel.Information,
            Grid.Bot.Observability.LogEventCatalog.ScriptCompleted,
            CreateLifecycleFields(outcome, source, contextType, duration, scriptHash),
            null,
            static (_, _) => "Script completed");
    }

    private static List<KeyValuePair<string, object>> CreateLifecycleFields(
        string outcome,
        string source,
        string contextType,
        TimeSpan duration,
        string scriptHash)
    {
        var fields = new List<KeyValuePair<string, object>>
        {
            new("outcome", outcome),
            new("source", source),
            new("context_type", contextType),
            new("duration_ms", (long)duration.TotalMilliseconds)
        };

        if (!string.IsNullOrEmpty(scriptHash))
            fields.Add(new("script_hash", scriptHash));

        return fields;
    }

    private static void LogCompleted(
        ILogger logger,
        ExecutionRecord record,
        TimeSpan duration)
        => LogCompleted(logger, record.Source, record.ContextType, record.Outcome, duration, record.ScriptHash);

    [GeneratedRegex(@"```(.*?)\s(.*?)```", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex CodeBlockRegex();
    [GeneratedRegex("[\"“‘”]", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex QuotesRegex();
    [GeneratedRegex(@"Execute Script:(\d+): (.+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex GridSyntaxErrorRegex();
    [GeneratedRegex(@"{{(\d{1,2})}}", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex FormatPartRegex();
}

#region MODULE PROXIES

#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member
#pragma warning disable GRID004 // Place types in the appropriate folder
#pragma warning disable GRID005 // Use one type per file
#pragma warning disable GRID010 // Document public and protected declarations

public class ExecuteScriptTextCommand(ExecuteScript executeScriptCommand) : TextCommandModuleBase
{
    private readonly ExecuteScript _executeScriptCommand = executeScriptCommand ?? throw new ArgumentNullException(nameof(executeScriptCommand));

    protected override async Task BeforeExecuteAsync(CommandInfo command)
        => await _executeScriptCommand.BeforeExecuteAsync(new UnifiedCommandContext(Context)).ConfigureAwait(false);


    [Command("execute"), TextCommandSummary("Execute a script via raw text."), Alias("ex", "exc", "x")]
    public async Task DoExecuteScriptAsync([Remainder] string script = "")
        => await _executeScriptCommand.DoExecuteScriptAsync(new UnifiedCommandContext(Context), Context.GetAttachment(), script).ConfigureAwait(false);
}


[InteractionGroup("execute", "Commands used for executing Luau code.")]
[IntegrationType(ApplicationIntegrationType.GuildInstall, ApplicationIntegrationType.UserInstall)]
[CommandContextType(InteractionContextType.Guild, InteractionContextType.BotDm, InteractionContextType.PrivateChannel)]
public class ExecuteScriptInteraction(ExecuteScript executeScriptCommand) : InteractionModuleBase
{
    private readonly ExecuteScript _executeScriptCommand = executeScriptCommand ?? throw new ArgumentNullException(nameof(executeScriptCommand));

    public override async Task BeforeExecuteAsync(ICommandInfo command)
        => await _executeScriptCommand.BeforeExecuteAsync(new UnifiedCommandContext(Context)).ConfigureAwait(false);

    [SlashCommand("script", "Execute a script via raw text.")]
    public async Task ExecuteScriptFromTextAsync(
        [InteractionSummary("script", "The script to execute.")]
        string script
    ) => await _executeScriptCommand.DoExecuteScriptAsync(new UnifiedCommandContext(Context), null, script).ConfigureAwait(false);

    [SlashCommand("file", "Execute a script via a file.")]
    public async Task ExecuteScriptFromFileAsync(
        [InteractionSummary("file", "The file to execute.")]
        IAttachment file
    ) => await _executeScriptCommand.DoExecuteScriptAsync(new UnifiedCommandContext(Context), file).ConfigureAwait(false);
}

#pragma warning restore GRID010 // Document public and protected declarations
#pragma warning restore GRID005 // Use one type per file
#pragma warning restore GRID004 // Place types in the appropriate folder
#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member

#endregion