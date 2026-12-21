using System.Net.Http;
using System.Net.Sockets;

enum HttpFailureKind
{
    Other, Timeout, Offline, Blocked, TooLarge, InvalidContent, RateLimited, Unavailable
}

sealed class HttpFetchException : Exception
{
    public HttpFailureKind Kind { get; }
    public TimeSpan? RetryAfter { get; }
    public HttpFetchException(HttpFailureKind kind, string message, Exception inner = null,
        TimeSpan? retryAfter = null) : base(message, inner)
    {
        Kind = kind;
        RetryAfter = retryAfter;
    }
}

sealed record HttpFetchResult(
    int StatusCode, byte[] Body, string ContentType, TimeSpan? RetryAfter, Uri FinalUri);

interface IHttpTransport
{
    Task<HttpFetchResult> GetAsync(string url, int maxBytes, TimeSpan timeout,
        string accept, CancellationToken cancellationToken, Func<Uri, bool> allowedHost = null);
}

static class HttpData
{
    const int MaxRedirects = 4;
    // Manual redirect handling: every hop is revalidated as HTTPS before any
    // request is sent, so an HTTP (or file) redirect cannot leak a request.
    static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.All
    });

    public static IHttpTransport DefaultTransport { get; } = new SharedHttpsTransport();

    internal static Uri ValidateRedirect(Uri current, string location)
    {
        if (current == null || !current.IsAbsoluteUri || current.Scheme != Uri.UriSchemeHttps)
            throw new IOException("Only HTTPS downloads are allowed. / Apenas downloads HTTPS são permitidos.");
        if (String.IsNullOrWhiteSpace(location))
            throw new IOException("Redirect without a target address was blocked.");
        if (!Uri.TryCreate(current, location, out var target) || !target.IsAbsoluteUri)
            throw new IOException("Invalid redirect address was blocked.");
        if (target.Scheme != Uri.UriSchemeHttps)
            throw new IOException("A redirect to a non-HTTPS address was blocked. / Redirecionamento sem HTTPS foi bloqueado.");
        if (!String.IsNullOrEmpty(target.UserInfo))
            throw new IOException("A redirect containing credentials was blocked.");
        return target;
    }

    internal static void ValidateTarget(Uri target, Func<Uri, bool> allowedHost)
    {
        if (target == null || !target.IsAbsoluteUri || target.Scheme != Uri.UriSchemeHttps)
            throw new IOException("Only HTTPS downloads are allowed. / Apenas downloads HTTPS são permitidos.");
        if (!String.IsNullOrEmpty(target.UserInfo))
            throw new IOException("A URL containing credentials was blocked.");
        if (allowedHost != null && !allowedHost(target))
            throw new IOException("A URL outside the allowed provider hosts was blocked.");
    }

    public static HttpFetchResult Get(string url, int maxBytes, TimeSpan timeout, string accept,
        CancellationToken cancellationToken = default, Func<Uri, bool> allowedHost = null) =>
        DefaultTransport.GetAsync(url, maxBytes, timeout, accept, cancellationToken, allowedHost)
            .GetAwaiter().GetResult();

    // Compatibility wrapper retained for existing callers/tests that expect a
    // bounded byte[] and IOException for unsupported or failed downloads.
    public static async Task<byte[]> DownloadAsync(string url, int limit)
    {
        try
        {
            var result = await DefaultTransport.GetAsync(url, limit, TimeSpan.FromSeconds(12),
                null, CancellationToken.None,
                uri => uri != null && uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps
                    && string.IsNullOrEmpty(uri.UserInfo)
                    && (string.Equals(uri.Host, "psxdatacenter.com", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(uri.Host, "raw.githubusercontent.com",
                            StringComparison.OrdinalIgnoreCase))).ConfigureAwait(false);
            if (result.StatusCode < 200 || result.StatusCode > 299)
                throw new HttpRequestException("HTTP " + result.StatusCode);
            return result.Body;
        }
        catch (HttpFetchException ex)
        {
            throw new IOException(ex.Message, ex);
        }
    }

    sealed class SharedHttpsTransport : IHttpTransport
    {
        public async Task<HttpFetchResult> GetAsync(string url, int maxBytes, TimeSpan timeout,
            string accept, CancellationToken cancellationToken, Func<Uri, bool> allowedHost = null)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
                || !String.IsNullOrEmpty(uri.UserInfo))
                throw new IOException("Only HTTPS downloads are allowed. / Apenas downloads HTTPS são permitidos.");
            ValidateTarget(uri, allowedHost);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (timeout > TimeSpan.Zero) timeoutCts.CancelAfter(timeout);
            Uri current = uri;
            try
            {
                for (int redirect = 0; redirect <= MaxRedirects; redirect++)
                {
                    // Validate every hop before any request is sent.
                    try { ValidateTarget(current, allowedHost); }
                    catch (IOException ex)
                    {
                        throw new HttpFetchException(HttpFailureKind.Blocked, ex.Message, ex);
                    }
                    using var request = new HttpRequestMessage(HttpMethod.Get, current);
                    request.Headers.UserAgent.ParseAdd(AppInfo.UserAgent);
                    if (!String.IsNullOrWhiteSpace(accept)) request.Headers.Accept.ParseAdd(accept);
                    using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                        timeoutCts.Token).ConfigureAwait(false);
                    int code = (int)response.StatusCode;
                    if (code is 301 or 302 or 303 or 307 or 308)
                    {
                        if (redirect == MaxRedirects)
                            throw new HttpFetchException(HttpFailureKind.Blocked,
                                "Too many HTTPS redirects were blocked.");
                        string location = response.Headers.Location?.OriginalString;
                        try
                        {
                            current = ValidateRedirect(current, location);
                            ValidateTarget(current, allowedHost);
                        }
                        catch (IOException ex)
                        {
                            throw new HttpFetchException(HttpFailureKind.Blocked, ex.Message, ex);
                        }
                        continue;
                    }
                    var finalUri = response.RequestMessage?.RequestUri ?? current;
                    try { ValidateTarget(finalUri, allowedHost); }
                    catch (IOException ex)
                    {
                        throw new HttpFetchException(HttpFailureKind.Blocked, ex.Message, ex);
                    }
                    if (response.Content.Headers.ContentLength > maxBytes)
                        throw new HttpFetchException(HttpFailureKind.TooLarge,
                            "Download maior que o limite permitido.");
                    var retryAfter = ReadRetryAfter(response);
                    byte[] body;
                    if (code is 204 or 205 or 304)
                    {
                        body = Array.Empty<byte>();
                    }
                    else
                    {
                        await using var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token)
                            .ConfigureAwait(false);
                        using var memory = new MemoryStream();
                        byte[] buffer = new byte[81920];
                        int count;
                        while ((count = await stream.ReadAsync(buffer, timeoutCts.Token).ConfigureAwait(false)) > 0)
                        {
                            if (memory.Length + count > maxBytes)
                                throw new HttpFetchException(HttpFailureKind.TooLarge,
                                    "Download maior que o limite permitido.");
                            memory.Write(buffer, 0, count);
                        }
                        body = memory.ToArray();
                    }
                    string contentType = response.Content.Headers.ContentType?.ToString() ?? "";
                    return new HttpFetchResult(code, body, contentType, retryAfter, finalUri);
                }
                throw new IOException("Too many HTTPS redirects were blocked.");
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new HttpFetchException(HttpFailureKind.Timeout, "Tempo limite da conexão excedido.",
                    null);
            }
            catch (HttpRequestException ex) when (IsOffline(ex))
            {
                throw new HttpFetchException(HttpFailureKind.Offline,
                    "Sem conexão com a internet.", ex);
            }
            catch (HttpFetchException)
            {
                throw;
            }
            catch (IOException ex)
            {
                throw new HttpFetchException(HttpFailureKind.Offline, ex.Message, ex);
            }
            catch (HttpRequestException ex)
            {
                throw new HttpFetchException(HttpFailureKind.Other, ex.Message, ex);
            }
        }

        static bool IsOffline(HttpRequestException ex)
        {
            if (ex.InnerException is SocketException) return true;
            for (Exception current = ex; current != null; current = current.InnerException)
                if (current is SocketException or IOException && current is not HttpRequestException)
                    return true;
            string message = ex.Message ?? "";
            return Regex.IsMatch(message,
                @"(?i)name or service not known|no such host|network|unreachable|connection refused|connection reset|conexão|rede");
        }

        static TimeSpan? ReadRetryAfter(HttpResponseMessage response)
        {
            var retry = response.Headers.RetryAfter;
            if (retry == null) return null;
            if (retry.Delta is TimeSpan delta)
                return delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
            if (retry.Date is DateTimeOffset date)
            {
                TimeSpan wait = date - DateTimeOffset.UtcNow;
                return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
            }
            return null;
        }
    }
}
