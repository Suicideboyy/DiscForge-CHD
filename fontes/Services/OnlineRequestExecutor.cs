/// <summary>Per-host request spacing, single-flight concurrency and Retry-After
/// cooldown. Obsolete callers are cancelled while waiting for their slot.</summary>
sealed class HostRateLimiter
{
    sealed class HostState
    {
        public readonly SemaphoreSlim Gate = new(1, 1);
        public DateTimeOffset NextStart = DateTimeOffset.MinValue;
        public DateTimeOffset BlockedUntil = DateTimeOffset.MinValue;
        public HttpFailureKind BlockedKind = HttpFailureKind.RateLimited;
    }

    readonly object lockObject = new();
    readonly Dictionary<string, HostState> hosts = new(StringComparer.OrdinalIgnoreCase);
    readonly TimeSpan minInterval;
    readonly TimeProvider time;

    public HostRateLimiter(TimeSpan minInterval, TimeProvider time = null)
    {
        this.minInterval = minInterval < TimeSpan.Zero ? TimeSpan.Zero : minInterval;
        this.time = time ?? TimeProvider.System;
    }

    public async Task<T> RunAsync<T>(string host, Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        HostState state;
        lock (lockObject)
        {
            if (!hosts.TryGetValue(host, out state))
                hosts[host] = state = new HostState();
        }
        await state.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            DateTimeOffset now = time.GetUtcNow();
            lock (state)
            {
                if (state.BlockedUntil > now)
                    throw new HttpFetchException(state.BlockedKind,
                        state.BlockedKind == HttpFailureKind.RateLimited
                            ? "Limite de consultas atingido."
                            : "Serviço temporariamente indisponível.",
                        null, state.BlockedUntil - now);
            }
            TimeSpan wait = state.NextStart - now;
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, time, cancellationToken).ConfigureAwait(false);
            lock (state)
            {
                now = time.GetUtcNow();
                if (state.BlockedUntil > now)
                    throw new HttpFetchException(state.BlockedKind,
                        state.BlockedKind == HttpFailureKind.RateLimited
                            ? "Limite de consultas atingido."
                            : "Serviço temporariamente indisponível.",
                        null, state.BlockedUntil - now);
                state.NextStart = now + minInterval;
            }
            return await action(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            state.Gate.Release();
        }
    }

    public void Block(string host, TimeSpan duration,
        HttpFailureKind kind = HttpFailureKind.RateLimited)
    {
        if (duration <= TimeSpan.Zero) return;
        HostState state;
        lock (lockObject)
        {
            if (!hosts.TryGetValue(host, out state))
                hosts[host] = state = new HostState();
        }
        lock (state)
        {
            DateTimeOffset until = time.GetUtcNow() + duration;
            if (until > state.BlockedUntil)
            {
                state.BlockedUntil = until;
                state.BlockedKind = kind;
            }
        }
    }
}
