namespace Grid.Bot.ClientSettings.Internal;

using System;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;


/// <summary>
/// Refresh ahead cached value.
/// </summary>
internal class RefreshAhead<T> : IDisposable
{
    private DateTime _LastRefresh = DateTime.MinValue;
    private bool _RunningRefresh;
    private TimeSpan _RefreshInterval;

    private readonly Timer _RefreshTimer;
    private readonly Func<T, T> _RefreshDelegate;
    private readonly ILogger _logger;

    /// <summary>
    /// Gets the interval since refresh.
    /// </summary>
    public TimeSpan IntervalSinceRefresh => DateTime.Now.Subtract(_LastRefresh);

    /// <summary>
    /// Gets the currently cached value.
    /// </summary>
    public T Value { get; private set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshAhead{T}"/> class.
    /// </summary>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    public RefreshAhead(TimeSpan refreshInterval, Func<T> refreshDelegate)
        : this(default(T), refreshInterval, _ => refreshDelegate())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshAhead{T}"/> class.
    /// </summary>
    /// <param name="initialValue">The initial value.</param>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    public RefreshAhead(T initialValue, TimeSpan refreshInterval, Func<T> refreshDelegate)
        : this(initialValue, refreshInterval, _ => refreshDelegate())
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshAhead{T}"/> class.
    /// </summary>
    /// <param name="initialValue">The initial value.</param>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="refreshDelegate"/> is <see langword="null"/>.</exception>
    public RefreshAhead(T initialValue, TimeSpan refreshInterval, Func<T, T> refreshDelegate)
        : this(initialValue, refreshInterval, refreshDelegate, NullLogger.Instance)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshAhead{T}"/> class.
    /// </summary>
    /// <param name="initialValue">The initial value.</param>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    /// <param name="logger">The logger.</param>
    public RefreshAhead(T initialValue, TimeSpan refreshInterval, Func<T, T> refreshDelegate, ILogger logger)
    {
        _RefreshInterval = refreshInterval;
        _RefreshDelegate = refreshDelegate ?? throw new ArgumentNullException(nameof(refreshDelegate));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        Value = initialValue;
        _LastRefresh = DateTime.UtcNow;

        var refreshIntervalInMilliseconds = (int)refreshInterval.TotalMilliseconds;
        _RefreshTimer = new Timer(_ => Refresh(), null, refreshIntervalInMilliseconds, refreshIntervalInMilliseconds);
    }

    /// <summary>
    /// Sets a new refresh interval.
    /// </summary>
    /// <param name="newRefreshInterval">The new refresh interval.</param>
    public void SetRefreshInterval(TimeSpan newRefreshInterval)
    {
        var timeSinceLastRefresh = DateTime.UtcNow - _LastRefresh;
        var nextRunTime = newRefreshInterval - timeSinceLastRefresh;
        if (nextRunTime.TotalMilliseconds < 0.0) nextRunTime = TimeSpan.Zero;

        _RefreshTimer.Change(nextRunTime, newRefreshInterval);
        _RefreshInterval = newRefreshInterval;
    }

    /// <summary>
    /// Manually refreshes the current data.
    /// </summary>
    public void Refresh()
    {
        if (_RunningRefresh) return;

        _RunningRefresh = true;

        bool refreshTimer = true;
        try
        {
            Value = _RefreshDelegate.Invoke(Value);

            _LastRefresh = DateTime.UtcNow;
        }
        catch (ThreadAbortException)
        {
            refreshTimer = false;

            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Refresh-ahead cache refresh failed.");
        }
        finally
        {
            _RunningRefresh = false;

            if (refreshTimer)
                _RefreshTimer.Change(_RefreshInterval, _RefreshInterval);
        }
    }

    /// <summary>
    /// Constructs the and populates a new instance of <see cref="RefreshAhead{T}"/>.
    /// </summary>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    /// <returns>A new instance of <see cref="RefreshAhead{T}"/>.</returns>
    public static RefreshAhead<T> ConstructAndPopulate(TimeSpan refreshInterval, Func<T> refreshDelegate) 
        => ConstructAndPopulate(refreshInterval, _ => refreshDelegate());

    /// <summary>
    /// Constructs the and populates a new instance of <see cref="RefreshAhead{T}"/>.
    /// </summary>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    /// <returns>A new instance of <see cref="RefreshAhead{T}"/>.</returns>
    public static RefreshAhead<T> ConstructAndPopulate(TimeSpan refreshInterval, Func<T, T> refreshDelegate) 
        => new(refreshDelegate(default(T)), refreshInterval, refreshDelegate);

    /// <summary>
    /// Constructs and populates a new instance with a logger.
    /// </summary>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>A new instance of <see cref="RefreshAhead{T}"/>.</returns>
    public static RefreshAhead<T> ConstructAndPopulate(TimeSpan refreshInterval, Func<T, T> refreshDelegate, ILogger logger)
        => new(refreshDelegate(default(T)), refreshInterval, refreshDelegate, logger);

    /// <summary>
    /// Constructs the and populates a new instance of <see cref="RefreshAhead{T}"/>.
    /// </summary>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    /// <returns>A new instance of <see cref="RefreshAhead{T}"/>.</returns>
    public static RefreshAhead<T> ConstructAndPopulate(TimeSpan refreshInterval, Func<Task<T>> refreshDelegate) 
        => ConstructAndPopulate(refreshInterval, _ => refreshDelegate().GetAwaiter().GetResult());

    /// <summary>
    /// Constructs the and populates a new instance of <see cref="RefreshAhead{T}"/>.
    /// </summary>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    /// <returns>A new instance of <see cref="RefreshAhead{T}"/>.</returns>
    public static RefreshAhead<T> ConstructAndPopulate(TimeSpan refreshInterval, Func<T, Task<T>> refreshDelegate) 
        => new(refreshDelegate(default(T)).GetAwaiter().GetResult(), refreshInterval, arg => refreshDelegate(arg).GetAwaiter().GetResult());

    /// <summary>
    /// Constructs and populates a new instance with an asynchronous delegate and logger.
    /// </summary>
    /// <param name="refreshInterval">The refresh interval.</param>
    /// <param name="refreshDelegate">The refresh delegate.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>A new instance of <see cref="RefreshAhead{T}"/>.</returns>
    public static RefreshAhead<T> ConstructAndPopulate(TimeSpan refreshInterval, Func<T, Task<T>> refreshDelegate, ILogger logger)
        => new(
            refreshDelegate(default(T)).GetAwaiter().GetResult(),
            refreshInterval,
            arg => refreshDelegate(arg).GetAwaiter().GetResult(),
            logger);

    #region IDisposable Members

    /// <inheritdoc cref="IDisposable.Dispose" />
    public void Dispose()
    {
        GC.SuppressFinalize(this);

        _RefreshTimer?.Dispose();
    }

    #endregion IDisposable Members
}