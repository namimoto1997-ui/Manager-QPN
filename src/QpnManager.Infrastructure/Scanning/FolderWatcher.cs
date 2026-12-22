using System.Collections.Concurrent;
using QpnManager.Application.Scanning;

namespace QpnManager.Infrastructure.Scanning;

/// <summary>
/// A coalesced burst of file system events. <see cref="RequiresFullRescan"/> is set for renames,
/// deletions and watcher buffer overflows, where per-path handling is not enough.
/// </summary>
public sealed record WatchBatch(string RootPath, IReadOnlyList<string> Paths, bool RequiresFullRescan);

/// <summary>
/// Wraps <see cref="FileSystemWatcher"/>: one debounced batch instead of one scan per event
/// (FR-501), a single handler at a time, and buffer overflow escalated to a full rescan.
/// </summary>
/// <remarks>
/// The watcher is only a trigger. Reconciliation always runs through <c>FolderIndexer</c>, so a
/// missed event, a sleeping laptop or an unplugged drive is repaired by the next scan.
/// </remarks>
public sealed class FolderWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly Func<WatchBatch, CancellationToken, Task> _handler;
    private readonly Action<Exception>? _onError;
    private readonly TimeSpan _debounce;
    private readonly ConcurrentDictionary<string, byte> _paths = new(PathSemantics.Comparer);
    private readonly Timer _timer;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    private int _rescanNeeded;
    private int _completedBatches;
    private int _disposed;

    public FolderWatcher(
        string rootPath,
        bool recursive,
        TimeSpan debounce,
        Func<WatchBatch, CancellationToken, Task> handler,
        Action<Exception>? onError = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
        _onError = onError;
        _debounce = debounce < TimeSpan.Zero ? TimeSpan.Zero : debounce;
        RootPath = Path.GetFullPath(rootPath);

        _watcher = new FileSystemWatcher(RootPath)
        {
            IncludeSubdirectories = recursive,
            NotifyFilter = NotifyFilters.FileName
                | NotifyFilters.DirectoryName
                | NotifyFilters.LastWrite
                | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
            EnableRaisingEvents = false,
        };
        _watcher.Created += OnChanged;
        _watcher.Changed += OnChanged;
        _watcher.Deleted += OnDeleted;
        _watcher.Renamed += OnRenamed;
        _watcher.Error += OnWatcherError;

        _timer = new Timer(_ => _ = FlushAsync(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public string RootPath { get; }

    /// <summary>Number of batches fully handled, for diagnostics and tests.</summary>
    public int CompletedBatches => Volatile.Read(ref _completedBatches);

    public void Start() => _watcher.EnableRaisingEvents = true;

    public void Stop() => _watcher.EnableRaisingEvents = false;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _watcher.EnableRaisingEvents = false;
        _watcher.Dispose();
        _timer.Dispose();
        _cts.Cancel();
        _cts.Dispose();
        _gate.Dispose();
    }

    private void OnChanged(object sender, FileSystemEventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _paths[e.FullPath] = 0;
        Schedule();
    }

    private void OnDeleted(object sender, FileSystemEventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _paths[e.FullPath] = 0;
        Interlocked.Exchange(ref _rescanNeeded, 1);
        Schedule();
    }

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        _paths[e.OldFullPath] = 0;
        _paths[e.FullPath] = 0;
        Interlocked.Exchange(ref _rescanNeeded, 1);
        Schedule();
    }

    private void OnWatcherError(object sender, ErrorEventArgs e)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        // Internal buffer overflow: events were lost, so the folder must be reconciled from scratch.
        Interlocked.Exchange(ref _rescanNeeded, 1);
        _onError?.Invoke(e.GetException());
        Schedule();
    }

    private void Schedule()
    {
        try
        {
            _timer.Change(_debounce, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // Disposed while an event was in flight.
        }
    }

    private async Task FlushAsync()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var paths = new List<string>();
        foreach (var key in _paths.Keys)
        {
            if (_paths.TryRemove(key, out _))
            {
                paths.Add(key);
            }
        }

        var requiresRescan = Interlocked.Exchange(ref _rescanNeeded, 0) == 1;
        if (paths.Count == 0 && !requiresRescan)
        {
            return;
        }

        CancellationToken token;
        try
        {
            token = _cts.Token;
            // One handler at a time: a scan reading the index while another writes it is wasted work.
            await _gate.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        try
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            await _handler(new WatchBatch(RootPath, paths, requiresRescan), token);
            Interlocked.Increment(ref _completedBatches);
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (ObjectDisposedException)
        {
            // Disposed while handler was starting.
        }
        catch (Exception ex)
        {
            _onError?.Invoke(ex);
        }
        finally
        {
            try
            {
                _gate.Release();
            }
            catch (ObjectDisposedException)
            {
                // Disposed while handler was running.
            }
        }
    }
}
