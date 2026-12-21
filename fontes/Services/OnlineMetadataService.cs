/// <summary>Online-first metadata lookup with a session-only bounded cache,
/// request coalescing, per-host spacing, Retry-After cooldowns and limited
/// retries. Only serial/platform/title leave the process; local paths and media
/// bytes are never transmitted.</summary>
sealed class OnlineMetadataService : IDisposable
{
    sealed class InFlight
    {
        public CancellationTokenSource Cts;
        public Task<LookupResult> Task;
        public int Waiters;
    }

    sealed class FetchOutcome
    {
        public bool Success;
        public LookupStatus Error = LookupStatus.Unavailable;
        public string Html = "";
        public string Detail = "";
        public TimeSpan? RetryAfter;
    }

    readonly IHttpTransport transport;
    readonly HostRateLimiter limiter;
    readonly TimeSpan requestTimeout;
    readonly int maxAttempts;
    readonly TimeSpan retryBaseDelay;
    readonly TimeProvider time;
    readonly SessionLruCache<string, LookupResult> cache;
    readonly SessionLruCache<string, LookupResult> negativeCache;
    readonly SessionLruCache<string, List<PsxDataCenterProvider.IndexEntry>> indexCache;
    readonly object inFlightLock = new();
    readonly Dictionary<string, InFlight> inFlight = new(StringComparer.Ordinal);
    readonly CancellationTokenSource lifetime = new();
    bool disposed;

    public OnlineMetadataService(IHttpTransport transport = null, HostRateLimiter limiter = null,
        TimeSpan? requestTimeout = null, int maxAttempts = 2, TimeSpan? retryBaseDelay = null,
        TimeProvider time = null, int maxEntries = 256, int cacheBytes = 512 * 1024,
        int maxIndexEntries = 6, long maxIndexBytes = 1_000_000,
        TimeSpan? cacheTtl = null, TimeSpan? negativeTtl = null)
    {
        this.transport = transport ?? HttpData.DefaultTransport;
        this.time = time ?? TimeProvider.System;
        this.limiter = limiter ?? new HostRateLimiter(TimeSpan.FromMilliseconds(300), this.time);
        this.requestTimeout = requestTimeout ?? TimeSpan.FromSeconds(4);
        this.maxAttempts = Math.Max(1, maxAttempts);
        this.retryBaseDelay = retryBaseDelay ?? TimeSpan.FromMilliseconds(200);
        cache = new SessionLruCache<string, LookupResult>(maxEntries, cacheBytes,
            cacheTtl ?? TimeSpan.FromMinutes(30), EstimateSize, this.time, StringComparer.Ordinal);
        negativeCache = new SessionLruCache<string, LookupResult>(maxEntries, Math.Max(1024, cacheBytes / 4),
            negativeTtl ?? TimeSpan.FromMinutes(2), _ => 512, this.time, StringComparer.Ordinal);
        indexCache = new SessionLruCache<string, List<PsxDataCenterProvider.IndexEntry>>(maxIndexEntries,
            maxIndexBytes, TimeSpan.FromMinutes(15), EstimateIndexSize, this.time, StringComparer.Ordinal);
    }

    public int CachedResults { get { return cache.Count + negativeCache.Count; } }
    public long CacheBytes { get { return cache.TotalBytes + negativeCache.TotalBytes; } }

    static long EstimateIndexSize(List<PsxDataCenterProvider.IndexEntry> list)
    {
        if (list == null) return 0;
        long size = 0;
        foreach (var entry in list)
            size += 160L + (((entry.Serial?.Length ?? 0) + (entry.Title?.Length ?? 0)
                + (entry.Region?.Length ?? 0) + (entry.Url?.Length ?? 0)) * 2L);
        return size;
    }

    static long EstimateSize(LookupResult result)
    {
        if (result == null) return 0;
        long size = 256;
        if (result.Metadata != null)
        {
            foreach (string value in new[]
            {
                result.Metadata.Title, result.Metadata.Serial, result.Metadata.Platform,
                result.Metadata.Region, result.Metadata.MediaType, result.Metadata.ReleaseDate,
                result.Metadata.Languages, result.Metadata.Revision, result.Metadata.DiscNumber,
                result.Metadata.Developer, result.Metadata.Publisher, result.Metadata.Genre,
                result.Metadata.CoverUrl, result.Metadata.Provider, result.Metadata.SourceUrl
            }) size += (value?.Length ?? 0) * 2L;
        }
        if (result.Candidates != null)
            foreach (var candidate in result.Candidates)
                size += 160 + ((candidate.Title?.Length ?? 0) + (candidate.SourceUrl?.Length ?? 0)) * 2L;
        return size + (result.Detail?.Length ?? 0) * 2L;
    }

    static LookupResult Clone(LookupResult source, bool fromCache)
    {
        if (source == null) return null;
        GameMetadata metadata = null;
        if (source.Metadata != null)
        {
            var s = source.Metadata;
            metadata = new GameMetadata
            {
                Title = s.Title, Serial = s.Serial, OriginalSerial = s.OriginalSerial,
                Platform = s.Platform, Region = s.Region, MediaType = s.MediaType,
                ReleaseDate = s.ReleaseDate, Year = s.Year, Languages = s.Languages,
                Revision = s.Revision, DiscNumber = s.DiscNumber, Developer = s.Developer,
                Publisher = s.Publisher, Genre = s.Genre, CoverUrl = s.CoverUrl,
                Provider = s.Provider, SourceUrl = s.SourceUrl, Confidence = s.Confidence,
                VolumeLabel = s.VolumeLabel
            };
        }
        return new LookupResult
        {
            Status = source.Status, Metadata = metadata,
            Candidates = source.Candidates == null ? new List<LookupCandidate>()
                : new List<LookupCandidate>(source.Candidates),
            Detail = source.Detail, RetryAfter = source.RetryAfter, FromCache = fromCache
        };
    }

    public async Task<LookupResult> LookupAsync(GameQuery query, CancellationToken cancellationToken = default)
    {
        if (disposed) throw new ObjectDisposedException(nameof(OnlineMetadataService));
        string platform = query?.Platform is "PS1" or "PS2" ? query.Platform : "";
        string serial = SerialNormalizer.Normalize(query?.Serial ?? "");
        string title = TitleNormalizer.CleanInputTitle(query?.Title ?? "");
        string region = PsxDataCenterProvider.NormalizeRegion(query?.Region ?? "");
        if (platform.Length == 0)
            return new LookupResult { Status = LookupStatus.InvalidResponse, Detail = "Platform is required." };
        if (serial.Length == 0 && title.Length == 0)
            return new LookupResult { Status = LookupStatus.NotFound, Detail = "No serial or title available." };
        string key = serial.Length > 0
            ? "S|" + platform + "|" + serial
            : "T|" + platform + "|" + TitleNormalizer.Key(title)
                + (region.Length > 0 ? "|R|" + region : "");
        if (cache.TryGet(key, out var cached))
            return Clone(cached, true);
        if (negativeCache.TryGet(key, out var missed))
            return Clone(missed, true);
        return await CoalesceAsync(key, async token =>
        {
            LookupResult result = serial.Length > 0
                ? await LookupSerialCoreAsync(serial, platform, token).ConfigureAwait(false)
                : await LookupTitleCoreAsync(title, platform, region, token).ConfigureAwait(false);
            if (result.Status is LookupStatus.Identified or LookupStatus.IdentifiedTitle
                or LookupStatus.Approximate or LookupStatus.Ambiguous)
                cache.Set(key, result);
            else if (result.Status == LookupStatus.NotFound)
                negativeCache.Set(key, result);
            return result;
        }, cancellationToken).ConfigureAwait(false);
    }

    async Task<LookupResult> CoalesceAsync(string key, Func<CancellationToken, Task<LookupResult>> factory,
        CancellationToken cancellationToken)
    {
        InFlight flight;
        lock (inFlightLock)
        {
            if (disposed) throw new ObjectDisposedException(nameof(OnlineMetadataService));
            if (!inFlight.TryGetValue(key, out flight))
            {
                flight = new InFlight
                {
                    Cts = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token),
                    Waiters = 1
                };
                inFlight[key] = flight;
                flight.Task = RunFlightAsync(key, flight, factory);
            }
            else
            {
                flight.Waiters++;
            }
        }
        try
        {
            return await flight.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            bool cancel = false;
            lock (inFlightLock)
            {
                flight.Waiters--;
                if (flight.Waiters <= 0)
                {
                    flight.Waiters = 0;
                    if (!flight.Task.IsCompleted)
                    {
                        if (inFlight.TryGetValue(key, out var current) && ReferenceEquals(current, flight))
                            inFlight.Remove(key);
                        cancel = true;
                    }
                }
            }
            if (cancel)
            {
                try { flight.Cts.Cancel(); } catch (Exception) { }
            }
        }
    }

    async Task<LookupResult> RunFlightAsync(string key, InFlight flight,
        Func<CancellationToken, Task<LookupResult>> factory)
    {
        try
        {
            return await factory(flight.Cts.Token).ConfigureAwait(false);
        }
        finally
        {
            lock (inFlightLock)
            {
                if (inFlight.TryGetValue(key, out var current) && ReferenceEquals(current, flight))
                    inFlight.Remove(key);
            }
            try { flight.Cts.Dispose(); } catch (Exception) { }
        }
    }

    async Task<LookupResult> LookupSerialCoreAsync(string serial, string platform, CancellationToken token)
    {
        string url = PsxDataCenterProvider.SerialUrl(serial, platform);
        var outcome = await FetchHtmlAsync(url, PsxDataCenterProvider.MaxPageBytes, token).ConfigureAwait(false);
        if (!outcome.Success) return Failure(outcome);
        GameMetadata metadata;
        try
        {
            metadata = PsxDataCenterProvider.ParsePage(outcome.Html, url, platform, serial);
        }
        catch (Exception ex)
        {
            return new LookupResult
            {
                Status = LookupStatus.InvalidResponse, Detail = "Invalid provider page: " + ex.Message,
                Metadata = null
            };
        }
        if (metadata == null)
            return new LookupResult
            {
                Status = LookupStatus.InvalidResponse,
                Detail = "Provider page did not match the requested serial/platform."
            };
        metadata.Confidence = "serial";
        return new LookupResult
        {
            Status = LookupStatus.Identified, Metadata = metadata,
            Detail = "Serial confirmed by " + PsxDataCenterProvider.ProviderName
        };
    }

    async Task<LookupResult> LookupTitleCoreAsync(string title, string platform, string regionHint,
        CancellationToken token)
    {
        string queryKey = TitleNormalizer.Key(title);
        if (queryKey.Length == 0)
            return new LookupResult { Status = LookupStatus.NotFound, Detail = "Title is empty." };
        var entries = new List<PsxDataCenterProvider.IndexEntry>();
        var regionOrder = new List<string> { "NTSC-U", "PAL", "NTSC-J" };
        if (regionHint.Length > 0 && regionOrder.Remove(regionHint))
            regionOrder.Insert(0, regionHint);
        else if (regionHint.Length > 0)
            regionOrder.Insert(0, regionHint);
        foreach (string region in regionOrder)
        {
            if (!PsxDataCenterProvider.TryRegionIndexUrl(platform, region, out string indexUrl))
                continue;
            string cacheKey = platform + "|" + region;
            if (indexCache.TryGet(cacheKey, out var cachedIndex))
            {
                entries.AddRange(cachedIndex);
                continue;
            }
            var outcome = await FetchHtmlAsync(indexUrl, PsxDataCenterProvider.MaxIndexBytes, token)
                .ConfigureAwait(false);
            if (!outcome.Success)
            {
                if (outcome.Error == LookupStatus.NotFound)
                {
                    indexCache.Set(cacheKey, new List<PsxDataCenterProvider.IndexEntry>());
                    continue;
                }
                return Failure(outcome);
            }
            List<PsxDataCenterProvider.IndexEntry> parsed;
            try
            {
                parsed = PsxDataCenterProvider.ParseRegionIndex(outcome.Html, indexUrl, region);
            }
            catch (Exception ex)
            {
                return new LookupResult
                {
                    Status = LookupStatus.InvalidResponse,
                    Detail = "Invalid provider index page: " + ex.Message
                };
            }
            indexCache.Set(cacheKey, parsed);
            entries.AddRange(parsed);
        }
        var unique = entries
            .GroupBy(e => e.Serial + "|" + e.Region + "|" + e.Url, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
        if (regionHint.Length > 0)
        {
            var regional = unique.Where(e =>
                string.Equals(PsxDataCenterProvider.NormalizeRegion(e.Region), regionHint,
                    StringComparison.OrdinalIgnoreCase)).ToList();
            if (regional.Count > 0) unique = regional;
        }
        var exact = unique.Where(e => TitleNormalizer.Key(e.Title) == queryKey).ToList();
        if (exact.Count > 0)
        {
            if (exact.Count > 1)
            {
                return new LookupResult
                {
                    Status = LookupStatus.Ambiguous,
                    Detail = "Multiple exact title matches (" + exact.Count + ").",
                    Candidates = exact.Take(10).Select(e => new LookupCandidate(
                        e.Title, e.Serial, e.Region, e.Url)).ToList()
                };
            }
            var match = exact[0];
            return await ResolveTitleCandidateAsync(match, platform, "title", LookupStatus.IdentifiedTitle,
                token).ConfigureAwait(false);
        }
        var scored = unique
            .Select(e => new { Entry = e, Score = TitleNormalizer.Similarity(title, e.Title) })
            .Where(x => x.Score >= 0.86)
            .OrderByDescending(x => x.Score)
            .ToList();
        if (scored.Count > 0)
        {
            double top = scored[0].Score;
            var near = scored.Where(x => x.Score >= Math.Max(0.86, top - 0.05)).ToList();
            if (near.Count > 1)
            {
                return new LookupResult
                {
                    Status = LookupStatus.Ambiguous,
                    Detail = "Multiple approximate title matches.",
                    Candidates = near.Take(10).Select(x => new LookupCandidate(
                        x.Entry.Title, x.Entry.Serial, x.Entry.Region, x.Entry.Url)).ToList()
                };
            }
            return await ResolveTitleCandidateAsync(near[0].Entry, platform, "approximate",
                LookupStatus.Approximate, token).ConfigureAwait(false);
        }
        return new LookupResult { Status = LookupStatus.NotFound, Detail = "No title match." };
    }

    async Task<LookupResult> ResolveTitleCandidateAsync(PsxDataCenterProvider.IndexEntry entry,
        string platform, string confidence, LookupStatus status, CancellationToken token)
    {
        var outcome = await FetchHtmlAsync(entry.Url, PsxDataCenterProvider.MaxPageBytes, token)
            .ConfigureAwait(false);
        if (!outcome.Success) return Failure(outcome);
        GameMetadata metadata;
        try
        {
            metadata = PsxDataCenterProvider.ParsePage(outcome.Html, entry.Url, platform, entry.Serial,
                PsxDataCenterProvider.NormalizeRegion(entry.Region));
        }
        catch (Exception ex)
        {
            return new LookupResult
            {
                Status = LookupStatus.InvalidResponse,
                Detail = "Invalid provider page: " + ex.Message
            };
        }
        if (metadata == null)
            return new LookupResult
            {
                Status = LookupStatus.InvalidResponse,
                Detail = "Provider page did not match the title candidate."
            };
        metadata.Confidence = confidence;
        return new LookupResult
        {
            Status = status, Metadata = metadata,
            Detail = (status == LookupStatus.Approximate ? "Approximate title match by "
                : "Title confirmed by ") + PsxDataCenterProvider.ProviderName
        };
    }

    static LookupResult Failure(FetchOutcome outcome) => new()
    {
        Status = outcome.Error, Detail = outcome.Detail, RetryAfter = outcome.RetryAfter
    };

    async Task<FetchOutcome> FetchHtmlAsync(string url, int maxBytes, CancellationToken token)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !HostAllowed(uri))
            return new FetchOutcome { Error = LookupStatus.InvalidResponse, Detail = "Provider URL blocked." };
        FetchOutcome last = null;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (token.IsCancellationRequested) token.ThrowIfCancellationRequested();
            try
            {
                var response = await limiter.RunAsync(uri.Host,
                    t => transport.GetAsync(url, maxBytes, requestTimeout, "text/html", t,
                        HostAllowed), token)
                    .ConfigureAwait(false);
                if (response.FinalUri == null || !HostAllowed(response.FinalUri))
                    return new FetchOutcome
                    {
                        Error = LookupStatus.InvalidResponse, Detail = "Provider redirect host blocked."
                    };
                int code = response.StatusCode;
                if (code >= 200 && code <= 299)
                {
                    if (response.Body == null || response.Body.Length == 0)
                        return new FetchOutcome
                        {
                            Error = LookupStatus.InvalidResponse, Detail = "Empty provider response."
                        };
                    if (!IsHtml(response.ContentType))
                        return new FetchOutcome
                        {
                            Error = LookupStatus.InvalidResponse, Detail = "Unexpected provider content type."
                        };
                    return new FetchOutcome
                    {
                        Success = true,
                        Html = PsxDataCenterProvider.DecodeHtml(response.Body, response.ContentType)
                    };
                }
                if (code == 404)
                    return new FetchOutcome
                    {
                        Error = LookupStatus.NotFound, Detail = "Provider returned 404."
                    };
                if (code == 429)
                {
                    TimeSpan wait = response.RetryAfter is TimeSpan retry && retry > TimeSpan.Zero
                        ? retry : TimeSpan.FromSeconds(30);
                    limiter.Block(uri.Host, wait, HttpFailureKind.RateLimited);
                    return new FetchOutcome
                    {
                        Error = LookupStatus.RateLimited, RetryAfter = wait,
                        Detail = "Provider rate limit reached."
                    };
                }
                if (code >= 500 || code == 408)
                {
                    if (response.RetryAfter is TimeSpan retry && retry > TimeSpan.Zero)
                    {
                        limiter.Block(uri.Host, retry, HttpFailureKind.Unavailable);
                        return new FetchOutcome
                        {
                            Error = LookupStatus.Unavailable, RetryAfter = retry,
                            Detail = "Provider temporarily unavailable (HTTP " + code + ")."
                        };
                    }
                    last = new FetchOutcome
                    {
                        Error = LookupStatus.Unavailable,
                        Detail = "Provider temporarily unavailable (HTTP " + code + ")."
                    };
                    if (attempt < maxAttempts)
                    {
                        await DelayBackoff(attempt, token).ConfigureAwait(false);
                        continue;
                    }
                    return last;
                }
                return new FetchOutcome
                {
                    Error = LookupStatus.InvalidResponse,
                    Detail = "Unexpected provider HTTP status " + code + "."
                };
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpFetchException ex)
            {
                if (ex.Kind == HttpFailureKind.RateLimited)
                    return new FetchOutcome
                    {
                        Error = LookupStatus.RateLimited, RetryAfter = ex.RetryAfter,
                        Detail = "Provider rate limit reached."
                    };
                if (ex.Kind == HttpFailureKind.Unavailable)
                    return new FetchOutcome
                    {
                        Error = LookupStatus.Unavailable, RetryAfter = ex.RetryAfter,
                        Detail = "Provider temporarily unavailable."
                    };
                if (ex.Kind is HttpFailureKind.TooLarge or HttpFailureKind.Blocked
                    or HttpFailureKind.InvalidContent)
                    return new FetchOutcome
                    {
                        Error = LookupStatus.InvalidResponse, Detail = ex.Message
                    };
                last = new FetchOutcome
                {
                    Error = ex.Kind == HttpFailureKind.Offline ? LookupStatus.Offline
                        : ex.Kind == HttpFailureKind.Timeout ? LookupStatus.Timeout
                        : LookupStatus.Unavailable,
                    Detail = ex.Message
                };
                if (attempt < maxAttempts)
                {
                    await DelayBackoff(attempt, token).ConfigureAwait(false);
                    continue;
                }
                return last;
            }
            catch (IOException ex)
            {
                return new FetchOutcome
                {
                    Error = LookupStatus.InvalidResponse, Detail = ex.Message
                };
            }
        }
        return last ?? new FetchOutcome
        {
            Error = LookupStatus.Unavailable, Detail = "Provider request failed."
        };
    }

    static bool HostAllowed(Uri uri) =>
        uri != null && uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.Equals(uri.Host, "psxdatacenter.com", StringComparison.OrdinalIgnoreCase);

    static bool IsHtml(string contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return true;
        return contentType.Contains("html", StringComparison.OrdinalIgnoreCase)
            || contentType.Contains("text/plain", StringComparison.OrdinalIgnoreCase)
            || contentType.Contains("xml", StringComparison.OrdinalIgnoreCase);
    }

    async Task DelayBackoff(int attempt, CancellationToken token)
    {
        if (retryBaseDelay <= TimeSpan.Zero) return;
        double factor = Math.Pow(2, Math.Max(0, attempt - 1));
        TimeSpan delay = TimeSpan.FromMilliseconds(Math.Min(5000,
            retryBaseDelay.TotalMilliseconds * factor));
        if (delay > TimeSpan.Zero)
            await Task.Delay(delay, time, token).ConfigureAwait(false);
    }

    public void Dispose()
    {
        lock (inFlightLock)
        {
            if (disposed) return;
            disposed = true;
        }
        try { lifetime.Cancel(); } catch (Exception) { }
        lock (inFlightLock)
        {
            foreach (var flight in inFlight.Values)
            {
                try { flight.Cts.Cancel(); } catch (Exception) { }
            }
            inFlight.Clear();
        }
        cache.Clear();
        negativeCache.Clear();
        indexCache.Clear();
        lifetime.Dispose();
    }
}
