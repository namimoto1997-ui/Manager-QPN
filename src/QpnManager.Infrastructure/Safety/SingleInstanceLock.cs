using System.Threading;

namespace QpnManager.Infrastructure.Safety;

/// <summary>
/// Process-wide mutual exclusion for the desktop app. Only one instance may own the named lock;
/// a second instance can detect that and exit without touching the database.
/// </summary>
public sealed class SingleInstanceLock : IDisposable
{
    private readonly Mutex _mutex;
    private readonly bool _owns;
    private bool _disposed;

    private SingleInstanceLock(Mutex mutex, bool owns)
    {
        _mutex = mutex;
        _owns = owns;
    }

    public bool IsAcquired => _owns && !_disposed;

    public static SingleInstanceLock TryAcquire(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A lock name is required.", nameof(name));
        }

        var mutex = new Mutex(initiallyOwned: false, name, out var createdNew);

        // If the mutex already existed, another instance owns it. `WaitOne` cannot be used to
        // detect this in-process because the same thread would re-enter its own mutex.
        if (!createdNew)
        {
            return new SingleInstanceLock(mutex, false);
        }

        var owns = false;
        try
        {
            owns = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // The previous owner exited without releasing; we now own it.
            owns = true;
        }

        return new SingleInstanceLock(mutex, owns);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_owns)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Already released or abandoned; nothing to do.
            }
        }

        _mutex.Dispose();
    }
}