namespace ArgbSync.App;

/// <summary>
/// One app per user session: two copies would fight over the same lights. A second launch
/// signals the first to show its window, then exits.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;
    private RegisteredWaitHandle? _registration;

    public SingleInstance(string name)
    {
        _mutex = new Mutex(initiallyOwned: true, $@"Local\{name}-instance", out var createdNew);
        IsFirst = createdNew;
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}-show");
    }

    public bool IsFirst { get; }

    public void SignalFirst() => _show.Set();

    /// <summary>Calls <paramref name="onShowRequested"/> (on a pool thread) whenever another launch asks.</summary>
    public void ListenForShowRequests(Action onShowRequested) =>
        _registration = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => onShowRequested(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _registration?.Unregister(null);
        if (IsFirst) _mutex.ReleaseMutex();
        _mutex.Dispose();
        _show.Dispose();
    }
}
