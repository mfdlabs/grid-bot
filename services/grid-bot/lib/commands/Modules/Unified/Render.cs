namespace Grid.Bot.UnifiedCommands.Public;

using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Text.Json.Serialization;

using Discord;
using Discord.Commands;
using Discord.Interactions;

using Prometheus;
using Grid.Bot.Metrics;
using Grid.Bot.Telemetry;

using Microsoft.Extensions.Options;

using Microsoft.Extensions.Logging;

using Grid.Commands;
using Grid.ProcessManagement.Core;

using Utility;
using Commands;

using GridJob = Grid.Client.Job;

using TextCommandSummary = Discord.Commands.SummaryAttribute;
using InteractionGroup = Discord.Interactions.GroupAttribute;
using InteractionSummary = Discord.Interactions.SummaryAttribute;

using TextCommandModuleBase = Discord.Commands.ModuleBase;
using InteractionModuleBase = Discord.Interactions.InteractionModuleBase;

/// <summary>
/// Represents the possible states of a thumbnail response.
/// </summary>
public enum ThumbnailResponseState
{
    /// <summary>
    /// Indicates that an error occurred while processing the thumbnail response.
    /// </summary>
    Error = 0,

    /// <summary>
    /// Indicates that the thumbnail response has been completed successfully.
    /// </summary>
    Completed = 1,

    /// <summary>
    /// Indicates that the thumbnail response is currently under review.
    /// </summary>
    InReview = 2,

    /// <summary>
    /// Indicates that the thumbnail response is currently pending.
    /// </summary>
    Pending = 3,

    /// <summary>
    /// Indicates that the thumbnail response is currently blocked.
    /// </summary>
    Blocked = 4,

    /// <summary>
    /// Indicates that the thumbnail response is temporarily unavailable.
    /// </summary>
    TemporarilyUnavailable = 5,
}

/// <summary>
/// Exception thrown when rbx-thumbnails returns a state that is not pending or completed.
/// </summary>
/// <remarks>
/// Construct a new instance of <see cref="ThumbnailResponseException"/>.
/// </remarks>
/// <param name="state">The <see cref="ThumbnailResponseState"/>.</param>
/// <param name="message">The message.</param>
/// <param name="innerException">The inner <see cref="Exception"/>.</param>
public class ThumbnailResponseException(ThumbnailResponseState state, string message, Exception innerException = null) : Exception(message, innerException)
{
    /// <summary>
    /// Gets the <see cref="ThumbnailResponseState"/>.
    /// </summary>
    public ThumbnailResponseState State { get; } = state;

    /// <inheritdoc cref="Exception.Message"/>
    public override string Message => $"The thumbnail response state was '{State}' and the message was '{base.Message}'";
}

/// <summary>
/// Provides functionality for rendering avatars and managing related metrics.
/// </summary>
public class Render
{

    #region Metrics

    private static readonly Gauge _avatarThumbnailsRbxThumbnailsRolloutPercent = GridBotMetrics.Renders.RbxThumbnailsRolloutPercent;
    private static readonly Gauge _avatarThumbnailsIdsNotToUseTotal = GridBotMetrics.Renders.BlockedIds;
    private static readonly Gauge _avatarThumbnailsLocalCacheSize = GridBotMetrics.Renders.LocalCacheSize;
    private static readonly Counter _avatarThumbnailsRbxThumbnailsStatusTotal = GridBotMetrics.Renders.RbxThumbnailsStatuses;
    private static readonly Counter _avatarThumbnailsRbxThumbnailsFetchTotal = GridBotMetrics.Renders.RbxThumbnailsFetches;
    private static readonly Counter _avatarThumbnailsRbxThumbnailsFetchBlacklistedIdUsedTotal = GridBotMetrics.Renders.RbxThumbnailsBlockedIdFetches;
    private static readonly Counter _avatarThumbnailsRenderedTotal = GridBotMetrics.Renders.ThumbnailsRendered;
    private static readonly Counter.Child _avatarThumbnailsOptedInToRbxThumbnailsTotal = GridBotMetrics.Renders.Backend.WithLabels(MetricLabelValues.RenderBackend.RbxThumbnails);
    private static readonly Counter.Child _avatarThumbnailsOptedOutOfRbxThumbnailsTotal = GridBotMetrics.Renders.Backend.WithLabels(MetricLabelValues.RenderBackend.GridServer);
    private static readonly Counter _avatarThumbnailsLegacyRejectedTotal = GridBotMetrics.Renders.LegacyRejections;
    private static readonly Counter _avatarThumbnailsLegacyErrorTotal = GridBotMetrics.Renders.LegacyErrors;

    #endregion Metrics

    /// <summary>
    /// Creates the render metric series whose labels come from enums at zero, so the first occurrence of each is counted by increase().
    /// </summary>
    /// <remarks>Call this at startup, after the metrics environment has been set.</remarks>
    public static void InitializeSeries()
    {
        foreach (var state in Enum.GetNames<ThumbnailResponseState>())
        {
            GridBotMetrics.Renders.RbxThumbnailsStatuses.WithLabels(state);
            GridBotMetrics.Renders.RbxThumbnailsErrors.WithLabels(state);
        }

        foreach (var commandType in new[] { ThumbnailCommandType.Avatar_R15_Action, ThumbnailCommandType.Closeup })
        {
            GridBotMetrics.Renders.RbxThumbnailsFetches.WithLabels(commandType.ToString());
            GridBotMetrics.Renders.ThumbnailsRendered.WithLabels(commandType.ToString());
        }
    }
    #region Dependencies

    private readonly IOptionsMonitor<AvatarOptions> _avatarOptions;
    private readonly ISettingsWriter _settingsWriter;

    private AvatarOptions _avatarSettings => _avatarOptions.CurrentValue;
    private readonly ILogger<Render> _logger;
    private readonly IJobManager _jobManager;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IRateLimiterRegistry _rateLimiterRegistry;
    private readonly IAdminUtility _adminUtility;

    #endregion Dependencies

    private readonly ExpirableDictionary<(long, ThumbnailCommandType), string> _localCachedPaths;
    private readonly ConcurrentBag<long> _idsNotToUse = []; // These IDs error out when trying to render (they are blocked? or they are moderated?)

    /// <summary>
    /// Construct a new instance of <see cref="Render"/>.
    /// </summary>
    /// <param name="avatarOptions">The <see cref="AvatarOptions"/>.</param>
    /// <param name="logger">The <see cref="ILogger"/>.</param>
    /// <param name="jobManager">The <see cref="IJobManager"/>.</param>
    /// <param name="httpClientFactory">The <see cref="IHttpClientFactory"/>.</param>
    /// <param name="rateLimiterRegistry">The <see cref="IRateLimiterRegistry"/>.</param>
    /// <param name="adminUtility">The <see cref="IAdminUtility"/>.</param>
    /// <param name="settingsWriter">The <see cref="ISettingsWriter"/>.</param>
    /// <exception cref="ArgumentNullException">
    /// - <paramref name="avatarOptions"/> cannot be null.
    /// - <paramref name="logger"/> cannot be null.
    /// - <paramref name="jobManager"/> cannot be null.
    /// - <paramref name="httpClientFactory"/> cannot be null.
    /// - <paramref name="rateLimiterRegistry"/> cannot be null.
    /// - <paramref name="adminUtility"/> cannot be null.
    /// - <paramref name="settingsWriter"/> cannot be null.
    /// </exception>
    public Render(
        IOptionsMonitor<AvatarOptions> avatarOptions,
        ILogger<Render> logger,
        IJobManager jobManager,
        IHttpClientFactory httpClientFactory,
        IRateLimiterRegistry rateLimiterRegistry,
        IAdminUtility adminUtility,
        ISettingsWriter settingsWriter
    )
    {
        _avatarOptions = avatarOptions ?? throw new ArgumentNullException(nameof(avatarOptions));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _jobManager = jobManager ?? throw new ArgumentNullException(nameof(jobManager));
        _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
        _rateLimiterRegistry = rateLimiterRegistry ?? throw new ArgumentNullException(nameof(rateLimiterRegistry));
        _adminUtility = adminUtility ?? throw new ArgumentNullException(nameof(adminUtility));
        _settingsWriter = settingsWriter ?? throw new ArgumentNullException(nameof(settingsWriter));

        if (!Uri.TryCreate(
                _avatarSettings.UsersApiUrl + _multiGetUsersByUsernamesEndpoint,
                UriKind.Absolute, out var multiGetUsersByUsernamesUri))
            throw new InvalidOperationException("Invalid Users API URL for multi-get users by usernames endpoint.");

        if (!Uri.TryCreate(
                _avatarSettings.UsersApiUrl + _multiGetUsersByIdsEndpoint,
                UriKind.Absolute, out var multiGetUsersByIdsUri))
            throw new InvalidOperationException("Invalid Users API URL for multi-get users by IDs endpoint.");

        _multiGetUsersByIdsFullUrl = multiGetUsersByIdsUri;
        _multiGetUsersByUsernamesFullUrl = multiGetUsersByUsernamesUri;

        _localCachedPaths = new(_avatarSettings.LocalCacheTtl);
        _localCachedPaths.EntryRemoved += OnLocalCacheEntryRemoved;

        foreach (var id in _avatarSettings.BlacklistUserIds)
            _idsNotToUse.Add(id);

        _avatarThumbnailsRbxThumbnailsRolloutPercent.Set(_avatarSettings.RbxThumbnailsRolloutPercent);
        _avatarThumbnailsIdsNotToUseTotal.Set(_idsNotToUse.Count);

        if (!_idsNotToUse.IsEmpty)
            _logger.LogWarning("Blacklisted user IDs: {user_ids}", string.Join(", ", _avatarSettings.BlacklistUserIds));

        Task.Factory.StartNew(PersistBlacklistedIdsThread, TaskCreationOptions.LongRunning);
    }

    #region Blacklisted IDs Runner

    private void PersistBlacklistedIdsThread()
    {
        while (true)
        {
            Task.Delay(_avatarSettings.BlacklistPersistPeriod).Wait();

            if (_avatarSettings.BlacklistUserIds.SequenceEqual(_idsNotToUse))
                continue;

            // Logging purposes: grab any new ones that were added.
            var newIds = _idsNotToUse.Except(_avatarSettings.BlacklistUserIds).ToArray();
            var removedIds = _avatarSettings.BlacklistUserIds.Except(_idsNotToUse).ToArray();

            _logger.LogWarning(
                "Blacklisted user IDs were updated. new_ids={new_ids}, removed_ids={removed_ids}",
                string.Join(", ", newIds),
                string.Join(", ", removedIds)
            );

            try
            {
                _settingsWriter.SetAsync(
                    AvatarOptions.SectionName,
                    nameof(AvatarOptions.BlacklistUserIds),
                    string.Join(',', _idsNotToUse)
                ).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Failed to persist blacklisted user IDs: {error_message}", ex.Message);
            }

            _avatarThumbnailsIdsNotToUseTotal.Inc();
        }
    }

    #endregion

    #region rbx-thumbnails

    private const string _avatarHeadshotEndpoint = "/v1/users/avatar-headshot";
    private const string _avatarEndpoint = "/v1/users/avatar";

    private void OnLocalCacheEntryRemoved(string path, RemovalReason reason)
    {
        _avatarThumbnailsLocalCacheSize.Dec();

        if (reason == RemovalReason.Expired)
        {
            _logger.LogWarning("The local cache entry '{path}' expired.", path);

            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to delete expired local cache entry.");
            }
        }
    }

    private class ThumbnailResponse
    {
        [JsonPropertyName("state")]
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public ThumbnailResponseState? State { get; set; }

        [JsonPropertyName("imageUrl")]
        public string ImageUrl { get; set; }
    }

    private async Task<string> PollThumbnailRequestUntilCompleteAsync(long userId, Func<Task<ThumbnailResponse>> func)
    {
        var response = await func().ConfigureAwait(false) ?? throw new ThumbnailResponseException(ThumbnailResponseState.Error, "The thumbnail response was null.");

        _avatarThumbnailsRbxThumbnailsStatusTotal.WithLabels(response.State.ToString()).Inc();

        if (response.State == ThumbnailResponseState.Completed)
            return response.ImageUrl;

        if (response.State != ThumbnailResponseState.Pending)
        {
            if (response.State != ThumbnailResponseState.InReview)
            {
                _idsNotToUse.Add(userId);

                _avatarThumbnailsIdsNotToUseTotal.Inc();
            }

            throw new ThumbnailResponseException(response.State.GetValueOrDefault(), "The thumbnail response was not pending.");
        }

        while (response.State == ThumbnailResponseState.Pending)
        {
            Task.Delay(1000).Wait();

            response = await func().ConfigureAwait(false);
        }

        if (response.State != ThumbnailResponseState.Completed)
        {
            if (response.State != ThumbnailResponseState.InReview)
            {
                _idsNotToUse.Add(userId);

                _avatarThumbnailsIdsNotToUseTotal.Inc();
            }

            throw new ThumbnailResponseException(response.State.GetValueOrDefault(), "The thumbnail response was not completed.");
        }

        return response.ImageUrl;
    }

    private async Task<string> DownloadThumbnailFileAsync(string url)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.png");
        var file = File.OpenWrite(path);

        using var client = _httpClientFactory.CreateClient("rbx-thumbnails");
        using var stream = await client.GetStreamAsync(url).ConfigureAwait(false) ?? throw new ThumbnailResponseException(ThumbnailResponseState.Error, "The thumbnail response stream was null");
        stream.CopyTo(file);

        file.Close();
        file.Dispose();

        return path;
    }

    private async Task<ThumbnailResponse> DoThumbnailRequestAsync(ThumbnailCommandType commandType, long userId)
    {
        var baseQuery = $"format=Png&size={_avatarSettings.RenderXDimension}x{_avatarSettings.RenderYDimension}";
        var requestUri = commandType switch
        {
            ThumbnailCommandType.Closeup => new UriBuilder(_avatarSettings.RbxThumbnailsUrl)
            {
                Path = _avatarHeadshotEndpoint,
                Query = $"userIds={userId}&{baseQuery}"
            }.Uri,
            ThumbnailCommandType.Avatar_R15_Action => new UriBuilder(_avatarSettings.RbxThumbnailsUrl)
            {
                Path = _avatarEndpoint,
                Query = $"userIds={userId}&{baseQuery}"
            }.Uri,
            _ => throw new ArgumentOutOfRangeException(nameof(commandType), commandType, "Unsupported thumbnail command type."),
        };

        using var client = _httpClientFactory.CreateClient("rbx-thumbnails");
        var response = await client.GetAsync(requestUri).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new ThumbnailResponseException(ThumbnailResponseState.Error, $"Failed to fetch thumbnail from URL: {requestUri}");

        var responseData = await response.Content.ReadFromJsonAsync<JsonElement>().ConfigureAwait(false);

        if (!responseData.TryGetProperty("data", out var data) || data.GetArrayLength() == 0)
            throw new ThumbnailResponseException(ThumbnailResponseState.Error, "The thumbnail response data was empty or missing.");

        return data.Deserialize<ThumbnailResponse[]>()?.FirstOrDefault() ?? throw new ThumbnailResponseException(ThumbnailResponseState.Error, "Failed to deserialize the thumbnail response.");
    }

    private async Task<string> DoFetchRbxThumbnailAsync(long userId, ThumbnailCommandType thumbnailCommandType)
    {
        _avatarThumbnailsLocalCacheSize.Inc();

        _logger.LogWarning(
            "Entry for user '{user_id}' with thumbnail_command_type='{thumbnail_command_type}' was not found in the local cache; " +
            "fetching from rbx-thumbnails and caching locally.",
            userId,
            thumbnailCommandType
        );

        var thumbnailUrl = await PollThumbnailRequestUntilCompleteAsync(
            userId,
            async () => await DoThumbnailRequestAsync(thumbnailCommandType, userId).ConfigureAwait(false)
        );
        return await DownloadThumbnailFileAsync(thumbnailUrl).ConfigureAwait(false);
    }

    private (Stream, string) DoRenderByRbxThumbnails(long userId, ThumbnailCommandType thumbnailCommandType)
    {
        _avatarThumbnailsOptedInToRbxThumbnailsTotal.Inc();

        _logger.LogWarning(
            "Trying to fetch thumbnail for user '{user_id}' via rbx-thumbnails with dimensions {width}x{height}",
            userId,
            _avatarSettings.RenderXDimension,
            _avatarSettings.RenderYDimension
        );

        _avatarThumbnailsRbxThumbnailsFetchTotal.WithLabels(thumbnailCommandType.ToString()).Inc();

        if (userId == 0)
            throw new ArgumentException("The user ID cannot be 0.", nameof(userId));

        if (_idsNotToUse.Contains(userId))
        {
            _avatarThumbnailsRbxThumbnailsFetchBlacklistedIdUsedTotal.Inc();

            throw new ThumbnailResponseException(ThumbnailResponseState.Blocked, "The user ID is blacklisted.");
        }

        if (thumbnailCommandType != ThumbnailCommandType.Closeup && thumbnailCommandType != ThumbnailCommandType.Avatar_R15_Action)
            throw new ArgumentException("The thumbnail command type must be either closeup or avatar_r15_action.", nameof(thumbnailCommandType));

        var userIds = new[] { userId };

        var path = _localCachedPaths.GetOrAdd(
            (userId, thumbnailCommandType),
            _ => DoFetchRbxThumbnailAsync(userId, thumbnailCommandType).GetAwaiter().GetResult()
        );

        using var file = File.OpenRead(path);
        var memoryStream = new MemoryStream();

        file.CopyTo(memoryStream);

        return (memoryStream, Path.GetFileName(path));
    }

    #endregion

    #region RCC renders

    private IEnumerable<object> GetThumbnailCommandArguments(string url, int x, int y)
    {
        yield return _avatarSettings.RenderAssetFetchUrl; // baseUrl
        yield return url; // characterAppearanceUrl
        yield return _avatarSettings.RenderThumbnailType; // fileExtension 
        yield return x; // x
        yield return y; // y

        // these are specific to closeups.
        yield return true; // quadratic
        yield return 30; // baseHatZoom
        yield return 100; // maxHatZoom
        yield return 0; // cameraOffsetX
        yield return 0; // cameraOffsetY
    }

    private string GetAvatarFetchUrl(long userId, long placeId)
        => $"{_avatarSettings.AvatarFetchUrl}?userId={userId}&placeId={placeId}";

    private string GetFileNameForRccThumbnail(long userId, long placeId, ThumbnailSettings settings)
    {
        var args = settings.Arguments;

        return $"{Guid.NewGuid()}_" +
               $"{userId}_" +
               $"{placeId}_" +
               $"{settings.Type}_" +
               $"{args[2]}_" +
               $"{args[3]}_" +
               $"{args[4]}_" +
               $"{args[5]}_" +
               $"{args[6]}_" +
               $"{args[7]}_" +
               $"{args[8]}_" +
               $"{args[9]}.{_avatarSettings.RenderThumbnailType.ToLower()}";
    }

    private async Task<(Stream, string)> DoRenderByRccAsync(
        long userId,
        long placeId,
        ThumbnailCommandType thumbnailCommandType,
        int sizeX,
        int sizeY
    )
    {
        var url = GetAvatarFetchUrl(userId, placeId);

        _logger.LogWarning(
            "Trying to render user '{user_id}' in place '{place_id}' with dimensions {width}x{height} using url '{url}'",
            userId,
            placeId,
            sizeX,
            sizeY,
            url
        );

        _avatarThumbnailsOptedOutOfRbxThumbnailsTotal.Inc();

        var settings = new ThumbnailSettings(thumbnailCommandType, [.. GetThumbnailCommandArguments(url, sizeX, sizeY)]);

#if !PRE_JSON_EXECUTION
        var renderScript = new ThumbnailCommand(settings);
#else
        var renderScript = Lua.NewScript(
            commandType.ToString(),
            ScriptProvider.GetScript(thumbnailCommandType),
            GetThumbnailArgs(url, sizeX, sizeY).ToArray()
        );
#endif

        var job = new Job(Guid.NewGuid().ToString());

        try
        {
            var (soap, _, rejectionReason) = _jobManager.NewJob(job, _avatarSettings.RenderJobTimeout.TotalSeconds, true);

            if (rejectionReason != null)
            {
                _avatarThumbnailsLegacyRejectedTotal.WithLabels(rejectionReason.ToString()).Inc();

                _logger.Error("The job was rejected: {0}", rejectionReason);

                return (null, null);
            }

            using (soap)
            {

                var result = await GridBotTelemetry.RunAsync(
                    GridBotTelemetry.Spans.GridSoapExecute,
                    () => soap.BatchJobExAsync(
                        new GridJob()
                        {
                            id = Guid.NewGuid().ToString(),
                            expirationInSeconds = _avatarSettings.RenderJobTimeout.TotalSeconds
                        },
                        renderScript
                    ),
                    ActivityKind.Client
                ).ConfigureAwait(false);

                Task.Run(() => _jobManager.CloseJob(job, true));

                var first = result.ElementAt(0);
                if (first != null)
                    return (new MemoryStream(Convert.FromBase64String(first.value)), GetFileNameForRccThumbnail(userId, placeId, settings));

                _avatarThumbnailsLegacyErrorTotal.Inc();

                _logger.LogError("The first return argument for the render was null; this may indicate a grid server issue.");

                return (null, null);
            }
        }
        catch (Exception ex)
        {
            Task.Run(() => _jobManager.CloseJob(job, false));
            _logger.LogError(ex, "Failed to render the legacy thumbnail.");
            _avatarThumbnailsLegacyErrorTotal.Inc();

            return (null, null);
        }
    }

    #endregion

    #region rbx-users

    private const string _multiGetUsersByUsernamesEndpoint = "/v1/usernames/users";
    private readonly Uri _multiGetUsersByUsernamesFullUrl;

    private async Task<long?> ResolveUserIdAsync(string username)
    {
        var request = new
        {
            excludeBannedUsers = false,
            usernames = new string[1] { username }
        };

        try
        {
            using var httpClient = _httpClientFactory.CreateClient();

            var response = await httpClient.PostAsJsonAsync(_multiGetUsersByUsernamesFullUrl, request);
            var responseData = await response.Content.ReadFromJsonAsync<JsonElement>();

            if (responseData.TryGetProperty("data", out var data) && data.GetArrayLength() > 0)
                return data[0].GetProperty("id").GetInt64();

            return null;
        }
        catch
        {
            return null;
        }
    }

    private const string _multiGetUsersByIdsEndpoint = "/v1/users";
    private readonly Uri _multiGetUsersByIdsFullUrl;

    private async Task<bool> DetermineIfUserExistsAsync(long id)
    {

        var request = new
        {
            excludeBannedUsers = false,
            userIds = new long[1] { id }
        };

        try
        {
            using var httpClient = _httpClientFactory.CreateClient();
            var response = await httpClient.PostAsJsonAsync(_multiGetUsersByIdsFullUrl, request);
            var responseData = await response.Content.ReadFromJsonAsync<JsonElement>();

            return responseData.TryGetProperty("data", out var data) && data.GetArrayLength() > 0;
        }
        catch
        {
            return false;
        }
    }

    #endregion

    /// <summary>
    /// Executes before the render command is processed, checking for admin status and flood control.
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
            switch (_rateLimiterRegistry.TryAcquireRender(context.User.Id))
            {
                case RateLimitScope.Global:
                    GridBotMetrics.Requests.FloodCheckRejections.WithLabels(MetricLabelValues.Feature.Render, MetricLabelValues.FloodScope.Global).Inc();
                    GridBotMetrics.Renders.Executions.WithLabels(MetricOutcomes.Rejected).Inc();

                    return Task.FromException(new ApplicationException("Too many people are using this command at once, please wait a few moments and try again."));
                case RateLimitScope.PerUser:
                    GridBotMetrics.Requests.FloodCheckRejections.WithLabels(MetricLabelValues.Feature.Render, MetricLabelValues.FloodScope.PerUser).Inc();
                    GridBotMetrics.Renders.Executions.WithLabels(MetricOutcomes.Rejected).Inc();

                    return Task.FromException(new ApplicationException("You are sending render commands too quickly, please wait a few moments and try again."));
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Renders a Roblox character by Roblox user ID.
    /// </summary>
    /// <param name="userNameOrId">The ID of the Roblox user.</param>
    /// <param name="context">The context of the unified command.</param>
    public async Task RenderAsync(IUnifiedCommandContext context, string userNameOrId)
    {
        var record = new RenderRecord();
        var stopwatch = Stopwatch.StartNew();

        using var inFlight = GridBotMetrics.Renders.InFlight.TrackInProgress();
        using var activity = GridBotTelemetry.Source.StartActivity(GridBotTelemetry.Spans.Render);

        try
        {
            await RenderCoreAsync(context, userNameOrId, record).ConfigureAwait(false);
        }
        catch
        {
            record.Outcome = MetricOutcomes.Exception;

            throw;
        }
        finally
        {
            activity.SetOutcome(record.Outcome);

            GridBotMetrics.Renders.Executions.WithLabels(record.Outcome).Inc();
            GridBotMetrics.Renders.Duration.WithLabels(record.Outcome).Observe(stopwatch.Elapsed.TotalSeconds);
        }
    }

    /// <summary>
    /// Holds the outcome of a render for metrics. Returns that happen before rendering starts are user errors.
    /// </summary>
    private sealed class RenderRecord
    {
        public string Outcome { get; set; } = MetricOutcomes.UserError;
    }

    private async Task RenderCoreAsync(IUnifiedCommandContext context, string userNameOrId, RenderRecord record)
    {
        if (!long.TryParse(userNameOrId, out var userId))
        {
            GridBotMetrics.Renders.UsernameLookups.Inc();

            var id = await ResolveUserIdAsync(userNameOrId).ConfigureAwait(false);
            if (id == null)
            {
                await context.RespondAsync($"The user by the name '{userNameOrId}' does not exist.").ConfigureAwait(false);

                return;
            }

            userId = id.Value;
        }

        if (userId < 1)
        {
            GridBotMetrics.Renders.InvalidInputs.WithLabels(MetricLabelValues.RenderInvalidInput.InvalidId).Inc();

            await context.RespondAsync("The ID must be greater than 0.").ConfigureAwait(false);

            return;
        }

        if (!await DetermineIfUserExistsAsync(userId).ConfigureAwait(false))
        {
            GridBotMetrics.Renders.InvalidInputs.WithLabels(MetricLabelValues.RenderInvalidInput.BannedUser).Inc();

            _logger.LogWarning("The input user ID {user_id} was linked to a banned user account.", userId);
            await context.RespondAsync($"The user '{userNameOrId}' is banned or does not exist.").ConfigureAwait(false);

            return;
        }

        _logger.LogInformation(
            "Trying to render the character for user '{user_id}' with place '{place_id}' and dimensions {width}x{height}",
            userId,
            _avatarSettings.PlaceIdForRenders,
            _avatarSettings.RenderXDimension,
            _avatarSettings.RenderYDimension
        );

        try
        {
            var thumbnailCommandType = Random.Shared.Next(0, 10) < 6
                ? ThumbnailCommandType.Avatar_R15_Action
                : ThumbnailCommandType.Closeup;

            _avatarThumbnailsRenderedTotal.WithLabels(thumbnailCommandType.ToString()).Inc();

            var (stream, fileName) = Random.Shared.Next() % 100 < _avatarSettings.RbxThumbnailsRolloutPercent
                ? DoRenderByRbxThumbnails(
                    userId,
                    thumbnailCommandType
                )
                : await DoRenderByRccAsync(
                    userId,
                    _avatarSettings.PlaceIdForRenders,
                    thumbnailCommandType,
                    _avatarSettings.RenderXDimension,
                    _avatarSettings.RenderYDimension
                );

            if (stream == null)
            {
                record.Outcome = MetricOutcomes.Exception;

                await context.RespondAsync("An error occurred while rendering the character.").ConfigureAwait(false);

                return;
            }

            using (stream)
                await context.RespondWithFileAsync(
                    stream,
                    fileName
                ).ConfigureAwait(false);

            record.Outcome = MetricOutcomes.Success;
        }
        catch (ThumbnailResponseException e)
        {
            record.Outcome = MetricOutcomes.Exception;

            GridBotMetrics.Renders.RbxThumbnailsErrors.WithLabels(e.State.ToString()).Inc();

            _logger.LogWarning("The thumbnail service responded with state={state}, message={message}", e.State, e.Message);

            if (e.State == ThumbnailResponseState.InReview)
            {
                // Bogus error here for the sake of the user. Like flood checker error.
                await context.RespondAsync("The thumbnail service placed the request in review, please try again later.").ConfigureAwait(false);

                return;
            }

            // Bogus error for anything else, we don't need this to be noted that we are using rbx-thumbnails.
            await context.RespondAsync($"The thumbnail service responded with the following state: {e.State}").ConfigureAwait(false);
        }
        catch (Exception e)
        {
            record.Outcome = MetricOutcomes.Exception;

            _logger.LogError(e, "An error occurred while rendering the character for user '{user}'", userNameOrId);

            await context.RespondAsync("An error occurred while rendering the character.").ConfigureAwait(false);
        }
    }
}

#region MODULE PROXIES

#pragma warning disable CS1591 // Missing XML comment for publicly visible type or member

public class RenderTextCommand(Render renderCommand) : TextCommandModuleBase
{
    private readonly Render _renderCommand = renderCommand ?? throw new ArgumentNullException(nameof(renderCommand));

    protected override async Task BeforeExecuteAsync(CommandInfo command)
        => await _renderCommand.BeforeExecuteAsync(new UnifiedCommandContext(Context)).ConfigureAwait(false);


    [Command("render"), TextCommandSummary("Renders a Roblox character by Roblox user ID."), Alias("r")]
    public async Task RenderAsync(string userNameOrId)
        => await _renderCommand.RenderAsync(new UnifiedCommandContext(Context), userNameOrId).ConfigureAwait(false);
}


[InteractionGroup("render", "Commands used for rendering a Roblox character.")]
[IntegrationType(ApplicationIntegrationType.GuildInstall, ApplicationIntegrationType.UserInstall)]
[CommandContextType(InteractionContextType.Guild, InteractionContextType.BotDm, InteractionContextType.PrivateChannel)]
public class RenderInteraction(Render renderCommand) : InteractionModuleBase
{
    private readonly Render _renderCommand = renderCommand ?? throw new ArgumentNullException(nameof(renderCommand));

    public override async Task BeforeExecuteAsync(ICommandInfo command)
        => await _renderCommand.BeforeExecuteAsync(new UnifiedCommandContext(Context)).ConfigureAwait(false);

    [SlashCommand("id", "Renders a Roblox character by Roblox user ID.")]
    public async Task RenderByIdAsync(
        [InteractionSummary("id", "The ID of the Roblox user.")]
        long id
    ) => await _renderCommand.RenderAsync(new UnifiedCommandContext(Context), id.ToString()).ConfigureAwait(false);

    [SlashCommand("username", "Renders a Roblox character by Roblox username.")]
    public async Task RenderByUsernameAsync(
        [InteractionSummary("username", "The username of the Roblox user.")]
        string username
    ) => await _renderCommand.RenderAsync(new UnifiedCommandContext(Context), username).ConfigureAwait(false);
}

#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member

#endregion