enum CoverStatus
{
    Loaded, NotFound, Offline, Timeout, RateLimited, Unavailable, Invalid
}

sealed class CoverResult
{
    public CoverStatus Status;
    public byte[] Bytes;
    public string Provider = "";
    public string Url = "";
    public int Width;
    public int Height;
    public string Detail = "";
    public bool FromCache;
}

static class CoverImageValidator
{
    public const int MaxBytes = 4_000_000;
    public const int MaxDimension = 4096;

    public static string DetectFormat(byte[] data)
    {
        if (data == null || data.Length < 8) return "";
        if (IsPng(data)) return "png";
        if (IsJpeg(data)) return "jpg";
        return "";
    }

    public static bool TryInspect(byte[] data, out int width, out int height, out string detail)
    {
        width = 0; height = 0; detail = "";
        if (data == null || data.Length < 16 || data.Length > MaxBytes)
        {
            detail = "Image size outside the allowed range.";
            return false;
        }
        if (IsPng(data)) return TryPng(data, out width, out height, out detail);
        if (IsJpeg(data)) return TryJpeg(data, out width, out height, out detail);
        detail = "Unsupported or invalid image signature.";
        return false;
    }

    static bool IsPng(byte[] data) => data.Length >= 8
        && data[0] == 137 && data[1] == 80 && data[2] == 78 && data[3] == 71
        && data[4] == 13 && data[5] == 10 && data[6] == 26 && data[7] == 10;

    static bool IsJpeg(byte[] data) => data.Length >= 4
        && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;

    static bool TryPng(byte[] data, out int width, out int height, out string detail)
    {
        width = 0; height = 0; detail = "";
        if (data.Length < 45) { detail = "PNG header missing."; return false; }
        int pos = 8;
        bool ihdr = false, idat = false, plte = false;
        long idatBytes = 0;
        byte pngColorType = 0;
        while (pos + 12 <= data.Length)
        {
            long lengthLong = ((long)data[pos] << 24) | ((long)data[pos + 1] << 16)
                | ((long)data[pos + 2] << 8) | data[pos + 3];
            if (lengthLong < 0 || lengthLong > data.Length - pos - 12)
            {
                detail = "PNG chunk length is invalid.";
                return false;
            }
            int length = (int)lengthLong;
            string type = Encoding.ASCII.GetString(data, pos + 4, 4);
            if (!Regex.IsMatch(type, "^[A-Za-z]{4}$"))
            {
                detail = "PNG chunk type is invalid.";
                return false;
            }
            uint expectedCrc = ((uint)data[pos + 8 + length] << 24)
                | ((uint)data[pos + 9 + length] << 16)
                | ((uint)data[pos + 10 + length] << 8)
                | data[pos + 11 + length];
            if (Crc32(data, pos + 4, length + 4) != expectedCrc)
            {
                detail = "PNG chunk CRC mismatch.";
                return false;
            }
            if (!ihdr && type != "IHDR")
            {
                detail = "PNG IHDR must be the first chunk.";
                return false;
            }
            if (type == "IHDR")
            {
                if (ihdr || length != 13)
                {
                    detail = "PNG IHDR chunk is invalid.";
                    return false;
                }
                width = (data[pos + 8] << 24) | (data[pos + 9] << 16) | (data[pos + 10] << 8) | data[pos + 11];
                height = (data[pos + 12] << 24) | (data[pos + 13] << 16) | (data[pos + 14] << 8) | data[pos + 15];
                byte bitDepth = data[pos + 16];
                pngColorType = data[pos + 17];
                bool legalDepth = pngColorType switch
                {
                    0 => bitDepth is 1 or 2 or 4 or 8 or 16,
                    2 => bitDepth is 8 or 16,
                    3 => bitDepth is 1 or 2 or 4 or 8,
                    4 => bitDepth is 8 or 16,
                    6 => bitDepth is 8 or 16,
                    _ => false
                };
                if (data[pos + 18] != 0 || data[pos + 19] != 0 || data[pos + 20] > 1
                    || !legalDepth)
                {
                    detail = "PNG IHDR fields are invalid.";
                    return false;
                }
                if (!ValidDimensions(width, height, out detail)) return false;
                ihdr = true;
            }
            else if (type == "PLTE")
            {
                if (!ihdr || idat || length <= 0 || length % 3 != 0 || length > 768)
                {
                    detail = "PNG palette chunk is invalid.";
                    return false;
                }
                plte = true;
            }
            else if (type == "IDAT")
            {
                if (pngColorType == 3 && !plte)
                {
                    detail = "Indexed PNG requires a palette before image data.";
                    return false;
                }
                idat = true;
                idatBytes += length;
            }
            else if (type == "IEND")
            {
                if (length != 0 || !idat || idatBytes <= 0 || pos + 12 != data.Length)
                {
                    detail = "PNG end chunk is invalid or has trailing data.";
                    return false;
                }
                return true;
            }
            pos += 12 + length;
        }
        detail = "PNG end chunk missing.";
        return false;
    }

    static bool TryJpeg(byte[] data, out int width, out int height, out string detail)
    {
        width = 0; height = 0; detail = "";
        if (data.Length < 8 || data[0] != 0xFF || data[1] != 0xD8)
        {
            detail = "JPEG signature missing.";
            return false;
        }
        int pos = 2;
        bool foundSof = false, foundSos = false;
        long scanBytes = 0;
        while (pos < data.Length)
        {
            if (data[pos] != 0xFF)
            {
                detail = "JPEG marker prefix missing.";
                return false;
            }
            while (pos < data.Length && data[pos] == 0xFF) pos++;
            if (pos >= data.Length)
            {
                detail = "JPEG marker is truncated.";
                return false;
            }
            byte marker = data[pos++];
            if (marker == 0xD9)
            {
                if (!foundSof || !foundSos || scanBytes <= 0 || pos != data.Length)
                {
                    detail = "JPEG end marker missing, scan missing, or trailing data present.";
                    return false;
                }
                return true;
            }
            if (marker == 0xD8 || marker == 0x00)
            {
                detail = "JPEG unexpected marker.";
                return false;
            }
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) continue;
            if (pos + 2 > data.Length)
            {
                detail = "JPEG segment length truncated.";
                return false;
            }
            int length = (data[pos] << 8) | data[pos + 1];
            if (length < 2 || pos + length > data.Length)
            {
                detail = "JPEG segment is truncated.";
                return false;
            }
            bool sof = marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7
                or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF;
            if (sof)
            {
                if (length < 8)
                {
                    detail = "JPEG frame header is invalid.";
                    return false;
                }
                int components = data[pos + 7];
                if (components < 1 || components > 4 || length != 8 + components * 3
                    || data[pos + 2] is not (8 or 12))
                {
                    detail = "JPEG frame header fields are invalid.";
                    return false;
                }
                height = (data[pos + 3] << 8) | data[pos + 4];
                width = (data[pos + 5] << 8) | data[pos + 6];
                foundSof = true;
                if (!ValidDimensions(width, height, out detail)) return false;
            }
            pos += length;
            if (marker == 0xDA)
            {
                foundSos = true;
                // Scan entropy-coded data for the next real marker, respecting
                // byte stuffing (FF 00) and restart markers; progressive JPEGs
                // may continue with more segments/scans until EOI.
                while (pos < data.Length)
                {
                    if (data[pos] != 0xFF) { scanBytes++; pos++; continue; }
                    int start = pos;
                    while (pos < data.Length && data[pos] == 0xFF) pos++;
                    if (pos >= data.Length)
                    {
                        detail = "JPEG scan data is truncated.";
                        return false;
                    }
                    byte next = data[pos++];
                    if (next == 0x00 || (next >= 0xD0 && next <= 0xD7)) continue;
                    pos = start;
                    break;
                }
            }
        }
        detail = "JPEG end marker missing.";
        return false;
    }

    static readonly uint[] CrcTable = BuildCrcTable();

    static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            table[i] = value;
        }
        return table;
    }

    static uint Crc32(byte[] data, int offset, int length)
    {
        uint crc = 0xFFFFFFFF;
        int end = offset + length;
        for (int i = offset; i < end; i++)
            crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
        return ~crc;
    }

    static bool ValidDimensions(int width, int height, out string detail)
    {
        detail = "";
        if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension)
        {
            detail = "Image dimensions outside the allowed range.";
            return false;
        }
        return true;
    }
}

/// <summary>Async online cover loader with a session-only bounded byte cache.
/// Covers are never written to disk; one fallback source is tried only when the
/// primary provider cover is unavailable/invalid for the exact serial.</summary>
sealed class CoverService : IDisposable
{
    sealed class InFlight
    {
        public CancellationTokenSource Cts;
        public Task<CoverResult> Task;
        public int Waiters;
    }

    readonly IHttpTransport transport;
    readonly HostRateLimiter limiter;
    readonly TimeSpan requestTimeout;
    readonly int maxAttempts;
    readonly TimeSpan retryBaseDelay;
    readonly TimeProvider time;
    readonly SessionLruCache<string, CoverResult> cache;
    readonly SessionLruCache<string, CoverResult> negativeCache;
    readonly object inFlightLock = new();
    readonly Dictionary<string, InFlight> inFlight = new(StringComparer.Ordinal);
    readonly CancellationTokenSource lifetime = new();
    bool disposed;

    public CoverService(IHttpTransport transport = null, HostRateLimiter limiter = null,
        TimeSpan? requestTimeout = null, int maxAttempts = 2, TimeSpan? retryBaseDelay = null,
        TimeProvider time = null, int maxEntries = 64, long maxBytes = 8 * 1024 * 1024,
        TimeSpan? cacheTtl = null, TimeSpan? negativeTtl = null)
    {
        this.transport = transport ?? HttpData.DefaultTransport;
        this.time = time ?? TimeProvider.System;
        this.limiter = limiter ?? new HostRateLimiter(TimeSpan.FromMilliseconds(300), this.time);
        this.requestTimeout = requestTimeout ?? TimeSpan.FromSeconds(8);
        this.maxAttempts = Math.Max(1, maxAttempts);
        this.retryBaseDelay = retryBaseDelay ?? TimeSpan.FromMilliseconds(200);
        cache = new SessionLruCache<string, CoverResult>(maxEntries, maxBytes,
            cacheTtl ?? TimeSpan.FromMinutes(30), r => (r?.Bytes?.Length ?? 0), this.time,
            StringComparer.Ordinal);
        negativeCache = new SessionLruCache<string, CoverResult>(Math.Max(16, maxEntries * 2),
            64 * 1024, negativeTtl ?? TimeSpan.FromMinutes(5), _ => 128, this.time, StringComparer.Ordinal);
    }

    public static string FallbackUrl(string serial, string platform)
    {
        if (!SerialNormalizer.IsCanonical(serial)) return "";
        return platform == "PS2"
            ? "https://raw.githubusercontent.com/xlenore/ps2-covers/main/covers/default/" + serial + ".jpg"
            : platform == "PS1"
            ? "https://raw.githubusercontent.com/xlenore/psx-covers/main/covers/default/" + serial + ".jpg"
            : "";
    }

    public Task<CoverResult> LoadBySerialAsync(string serial, string platform,
        CancellationToken cancellationToken = default) =>
        LoadAsync(serial, platform, "", cancellationToken);

    public async Task<CoverResult> LoadAsync(string serial, string platform, string providerCoverUrl = "",
        CancellationToken cancellationToken = default)
    {
        if (disposed) throw new ObjectDisposedException(nameof(CoverService));
        string canonical = SerialNormalizer.Normalize(serial);
        if (!SerialNormalizer.IsCanonical(canonical) || platform is not ("PS1" or "PS2"))
            return new CoverResult { Status = CoverStatus.NotFound, Detail = "Serial/platform unavailable." };
        string fallback = FallbackUrl(canonical, platform);
        string primary = ValidateProviderUrl(providerCoverUrl, canonical, platform);
        if (primary.Length == 0 && fallback.Length == 0)
            return new CoverResult { Status = CoverStatus.NotFound, Detail = "No cover source." };
        string key = platform + "|" + canonical + "|" + primary + "|" + fallback;
        var coalesced = await CoalesceAsync(key, async token =>
        {
            CoverResult last = null;
            if (primary.Length > 0)
            {
                last = await FetchCoverAsync(primary, "PSX Data Center", PsxHost, token)
                    .ConfigureAwait(false);
                if (last.Status == CoverStatus.Loaded) return last;
            }
            if (fallback.Length > 0)
            {
                var fallbackResult = await FetchCoverAsync(fallback,
                    platform == "PS2" ? "xlenore/ps2-covers" : "xlenore/psx-covers",
                    RawHost, token).ConfigureAwait(false);
                if (fallbackResult.Status == CoverStatus.Loaded) return fallbackResult;
                if (last == null) return fallbackResult;
                if (last.Status is CoverStatus.Offline or CoverStatus.Timeout) return last;
                if (fallbackResult.Status is CoverStatus.Offline or CoverStatus.Timeout)
                    return fallbackResult;
                return last;
            }
            return last ?? new CoverResult { Status = CoverStatus.NotFound };
        }, cancellationToken).ConfigureAwait(false);
        return coalesced;
    }

    static string ValidateProviderUrl(string url, string serial, string platform)
    {
        if (string.IsNullOrWhiteSpace(url)
            || !SerialNormalizer.IsCanonical(serial)
            || platform is not ("PS1" or "PS2")) return "";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "psxdatacenter.com", StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || uri.AbsolutePath.Contains("..", StringComparison.Ordinal))
            return "";
        string path = uri.AbsolutePath;
        string expectedPrefix = platform == "PS2" ? "/psx2/images2/covers/" : "/images/covers/";
        if (!path.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase)) return "";
        string ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".jpg" or ".jpeg" or ".png")) return "";
        string stem = Path.GetFileNameWithoutExtension(path);
        if (!string.Equals(stem, serial, StringComparison.OrdinalIgnoreCase)) return "";
        return uri.AbsoluteUri;
    }

    async Task<CoverResult> CoalesceAsync(string key, Func<CancellationToken, Task<CoverResult>> factory,
        CancellationToken cancellationToken)
    {
        InFlight flight;
        lock (inFlightLock)
        {
            if (disposed) throw new ObjectDisposedException(nameof(CoverService));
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

    async Task<CoverResult> RunFlightAsync(string key, InFlight flight,
        Func<CancellationToken, Task<CoverResult>> factory)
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

    async Task<CoverResult> FetchCoverAsync(string url, string provider,
        Func<Uri, bool> allowedHost, CancellationToken token)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !allowedHost(uri))
            return new CoverResult { Status = CoverStatus.Invalid, Url = url, Provider = provider,
                Detail = "Cover host blocked." };
        string cacheKey = uri.AbsoluteUri;
        if (cache.TryGet(cacheKey, out var cached))
            return Copy(cached, true);
        if (negativeCache.TryGet(cacheKey, out var missed))
            return Copy(missed, true);
        CoverResult last = null;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (token.IsCancellationRequested) token.ThrowIfCancellationRequested();
            try
            {
                var response = await limiter.RunAsync(uri.Host,
                    t => transport.GetAsync(url, CoverImageValidator.MaxBytes, requestTimeout,
                        "image/jpeg,image/png,image/*", t, allowedHost), token).ConfigureAwait(false);
                if (response.FinalUri == null || !allowedHost(response.FinalUri))
                    return Store(new CoverResult
                    {
                        Status = CoverStatus.Invalid, Url = url, Provider = provider,
                        Detail = "Cover redirect host blocked."
                    }, cacheKey, false);
                int code = response.StatusCode;
                if (code >= 200 && code <= 299)
                {
                    if (!IsImageContentType(response.ContentType))
                        return Store(new CoverResult
                        {
                            Status = CoverStatus.Invalid, Url = url, Provider = provider,
                            Detail = "Unexpected cover content type."
                        }, cacheKey, true);
                    if (!CoverImageValidator.TryInspect(response.Body, out int width, out int height,
                        out string detail))
                        return Store(new CoverResult
                        {
                            Status = CoverStatus.Invalid, Url = url, Provider = provider, Detail = detail
                        }, cacheKey, true);
                    var loaded = new CoverResult
                    {
                        Status = CoverStatus.Loaded, Bytes = response.Body, Provider = provider, Url = url,
                        Width = width, Height = height
                    };
                    cache.Set(cacheKey, loaded);
                    return loaded;
                }
                if (code == 404)
                    return Store(new CoverResult
                    {
                        Status = CoverStatus.NotFound, Url = url, Provider = provider,
                        Detail = "Cover not found (404)."
                    }, cacheKey, true);
                if (code == 429)
                {
                    TimeSpan wait = response.RetryAfter is TimeSpan retry && retry > TimeSpan.Zero
                        ? retry : TimeSpan.FromSeconds(30);
                    limiter.Block(uri.Host, wait, HttpFailureKind.RateLimited);
                    return new CoverResult
                    {
                        Status = CoverStatus.RateLimited, Url = url, Provider = provider,
                        Detail = "Cover provider rate limit reached."
                    };
                }
                if (code >= 500 || code == 408)
                {
                    if (response.RetryAfter is TimeSpan retry && retry > TimeSpan.Zero)
                    {
                        limiter.Block(uri.Host, retry, HttpFailureKind.Unavailable);
                        return new CoverResult
                        {
                            Status = CoverStatus.Unavailable, Url = url, Provider = provider,
                            Detail = "Cover provider temporarily unavailable."
                        };
                    }
                    last = new CoverResult
                    {
                        Status = CoverStatus.Unavailable, Url = url, Provider = provider,
                        Detail = "Cover provider HTTP " + code + "."
                    };
                    if (attempt < maxAttempts)
                    {
                        await DelayBackoff(attempt, token).ConfigureAwait(false);
                        continue;
                    }
                    return last;
                }
                return new CoverResult
                {
                    Status = CoverStatus.Invalid, Url = url, Provider = provider,
                    Detail = "Cover HTTP " + code + "."
                };
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpFetchException ex)
            {
                if (ex.Kind == HttpFailureKind.RateLimited)
                    return new CoverResult
                    {
                        Status = CoverStatus.RateLimited, Url = url, Provider = provider,
                        Detail = "Cover provider rate limit reached."
                    };
                if (ex.Kind == HttpFailureKind.Unavailable)
                    return new CoverResult
                    {
                        Status = CoverStatus.Unavailable, Url = url, Provider = provider,
                        Detail = "Cover provider temporarily unavailable."
                    };
                if (ex.Kind is HttpFailureKind.TooLarge or HttpFailureKind.Blocked
                    or HttpFailureKind.InvalidContent)
                    return new CoverResult
                    {
                        Status = CoverStatus.Invalid, Url = url, Provider = provider, Detail = ex.Message
                    };
                last = new CoverResult
                {
                    Status = ex.Kind == HttpFailureKind.Offline ? CoverStatus.Offline
                        : ex.Kind == HttpFailureKind.Timeout ? CoverStatus.Timeout
                        : CoverStatus.Unavailable,
                    Url = url, Provider = provider, Detail = ex.Message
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
                return new CoverResult
                {
                    Status = CoverStatus.Invalid, Url = url, Provider = provider, Detail = ex.Message
                };
            }
        }
        return last ?? new CoverResult
        {
            Status = CoverStatus.Unavailable, Url = url, Provider = provider,
            Detail = "Cover request failed."
        };
    }

    CoverResult Store(CoverResult result, string cacheKey, bool negative)
    {
        if (negative) negativeCache.Set(cacheKey, result);
        return result;
    }

    static CoverResult Copy(CoverResult source, bool fromCache) => new()
    {
        Status = source.Status, Bytes = source.Bytes, Provider = source.Provider, Url = source.Url,
        Width = source.Width, Height = source.Height, Detail = source.Detail, FromCache = fromCache
    };

    static bool PsxHost(Uri uri) =>
        uri != null && uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.Equals(uri.Host, "psxdatacenter.com", StringComparison.OrdinalIgnoreCase);

    static bool RawHost(Uri uri) =>
        uri != null && uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.Equals(uri.Host, "raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase);

    static bool IsImageContentType(string contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return true;
        return contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || contentType.Contains("octet-stream", StringComparison.OrdinalIgnoreCase);
    }

    async Task DelayBackoff(int attempt, CancellationToken token)
    {
        if (retryBaseDelay <= TimeSpan.Zero) return;
        TimeSpan delay = TimeSpan.FromMilliseconds(Math.Min(5000,
            retryBaseDelay.TotalMilliseconds * Math.Pow(2, Math.Max(0, attempt - 1))));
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
        lifetime.Dispose();
    }
}

/// <summary>Process-wide default online services (single shared HttpClient and
/// per-host limiters). Caches are cleared on application shutdown.</summary>
static class OnlineServices
{
    static readonly HostRateLimiter Limiter = new(TimeSpan.FromMilliseconds(300));
    static OnlineMetadataService metadata = new(HttpData.DefaultTransport, Limiter);
    static CoverService covers = new(HttpData.DefaultTransport, Limiter);
    public static OnlineMetadataService Metadata => metadata;
    public static CoverService Covers => covers;

    // Isolated UI tests replace the shared transport with deterministic in-process
    // fixtures so no permanent test contacts external services.
    internal static void ReplaceForTest(OnlineMetadataService metadataService, CoverService coverService)
    {
        var oldMetadata = metadata;
        var oldCovers = covers;
        metadata = metadataService ?? throw new ArgumentNullException(nameof(metadataService));
        covers = coverService ?? throw new ArgumentNullException(nameof(coverService));
        try { oldMetadata.Dispose(); } catch (Exception) { }
        try { oldCovers.Dispose(); } catch (Exception) { }
    }

    public static void Shutdown()
    {
        metadata.Dispose();
        covers.Dispose();
    }
}
