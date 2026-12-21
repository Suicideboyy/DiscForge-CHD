/// <summary>Owns one debounced selection query generation. Starting a new request
/// or cancelling increments the generation and cancels the previous operation, so
/// stale asynchronous results can never be applied to a newer selection.</summary>
sealed class LookupSession : IDisposable
{
    readonly object gate = new();
    readonly TimeProvider time;
    CancellationTokenSource pending;
    int generation;
    bool disposed;

    public LookupSession(TimeProvider time = null)
    {
        this.time = time ?? TimeProvider.System;
    }

    public int Generation { get { lock (gate) { return generation; } } }

    public bool IsCurrent(int value)
    {
        lock (gate) { return !disposed && value == generation; }
    }

    public void Cancel()
    {
        CancellationTokenSource previous;
        lock (gate)
        {
            generation++;
            previous = pending;
            pending = null;
        }
        CancelAndDispose(previous);
    }

    public async Task<(int Generation, T Result)> RunAsync<T>(
        Func<CancellationToken, Task<T>> action, TimeSpan debounce,
        CancellationToken external = default)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        CancellationTokenSource current;
        int value;
        lock (gate)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LookupSession));
            generation++;
            value = generation;
            var previous = pending;
            pending = CancellationTokenSource.CreateLinkedTokenSource(external);
            current = pending;
            if (previous != null)
            {
                try { previous.Cancel(); } catch (Exception) { }
            }
        }
        try
        {
            if (debounce > TimeSpan.Zero)
                await Task.Delay(debounce, time, current.Token).ConfigureAwait(false);
            var result = await action(current.Token).ConfigureAwait(false);
            return (value, result);
        }
        finally
        {
            lock (gate)
            {
                if (ReferenceEquals(pending, current)) pending = null;
            }
            current.Dispose();
        }
    }

    static void CancelAndDispose(CancellationTokenSource source)
    {
        if (source == null) return;
        // Cancel only: the RunAsync owner disposes its own CTS in the finally
        // block after the debounce/lookup operation has actually unwound.
        try { source.Cancel(); } catch (Exception) { }
    }

    public void Dispose()
    {
        CancellationTokenSource previous;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            generation++;
            previous = pending;
            pending = null;
        }
        CancelAndDispose(previous);
    }
}
