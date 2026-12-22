using Microsoft.Maui.Dispatching;

namespace Plugin.Maui.NTokenizers.Internal;

// Aliased: the Android implicit usings import both namespaces; the renderer's
// canvas draws the Graphics abstraction.
using IImage = Microsoft.Maui.Graphics.IImage;

/// <summary>
/// The view-held image store: the layout-time source of truth for how an image
/// renders. The op stream carries image facts only (URL, label, '=WxH' hints); the
/// sink asks the store at layout time — disabled: the icon+label fallback, cache
/// miss: a placeholder, cache hit: the resolved bitmap (the WrapCode precedent: the
/// mode is interpreted at layout time, the stamped ops are parse-invariant).
///
/// Fetching happens only when enabled — an injected <see cref="Resolver"/> (the app's
/// handler: package files, auth, custom schemes) or the <see cref="DownloadImages"/>
/// toggle (HTTP(S) only). Failures are silent: the placeholder stands (house taste —
/// Clipboard, Launcher). The cache is URL-keyed and cleared per parse (a new Stream
/// starts clean); a parse-generation guard drops stale arrivals after a reset.
/// </summary>
internal sealed class ImageStore
{
    private readonly IDispatcher _dispatcher;

    // The resolved bitmaps, URL-keyed (cleared per parse) and the URLs currently
    // being fetched (one fetch per URL at a time).
    private readonly Dictionary<string, IImage> _cache = new();
    private readonly HashSet<string> _inFlight = new();

    // The parse generation: bumped by Clear() so an arrival that lands after a reset
    // (a new Stream superseded the parse) is dropped instead of cached and painted.
    private int _generation;

    /// <summary>
    /// The app's resolver: returns the image for a URL from wherever the app keeps
    /// its pictures (package files, an authenticated feed, a custom scheme). Set
    /// from the view's <c>ImageResolver</c>; wins over <see cref="DownloadImages"/>.
    /// </summary>
    public Func<string, Task<IImage?>>? Resolver { get; set; }

    /// <summary>
    /// Whether the default HTTP downloader is on (the view's <c>DownloadImages</c>
    /// bindable). HTTP(S) only — <c>data:</c>/relative URLs stay the resolver's job.
    /// </summary>
    public bool DownloadImages { get; set; }

    /// <summary>Whether any fetch mode is on (resolver or toggle).</summary>
    public bool Enabled => Resolver is not null || DownloadImages;

    internal ImageStore(IDispatcher dispatcher) => _dispatcher = dispatcher;

    /// <summary>The cached bitmap for a URL, if the store resolved one.</summary>
    public bool TryGet(string url, out IImage image) => _cache.TryGetValue(url, out image!);

    /// <summary>
    /// Seeds the cache directly — the test harness's warm store (a replay over a
    /// seeded store is deterministic; no fetch, no dispatcher).
    /// </summary>
    internal void Seed(string url, IImage image)
    {
        lock (_gate)
        {
            _cache[url] = image;
        }
    }

    /// <summary>
    /// Clears the cache and in-flight set and bumps the generation: a new parse
    /// starts clean, and arrivals of the old parse are dropped on landing.
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            _cache.Clear();
            _inFlight.Clear();
            _generation++;
        }
    }

    // The gate guards the cache/in-flight/generation trio: EnsureLoaded runs on the
    // main thread, the arrival callback on the dispatcher, Clear from a Stream reset.
    private readonly object _gate = new();

    /// <summary>
    /// Ensures the image for <paramref name="url"/> is loading or cached: when
    /// enabled, kicks off one fetch (resolver or default downloader) and fires
    /// <paramref name="onArrived"/> on the main thread when a bitmap lands (never on
    /// failure or a stale generation — the placeholder stands, and nothing repaints).
    /// A cached URL or an in-flight one is a no-op — the in-flight fetch's arrival
    /// fires the callback that started it (the view's scan registers the same
    /// rescan action every time, so one registration serves them all).
    /// </summary>
    public void EnsureLoaded(string url, Action onArrived)
    {
        if (!Enabled || string.IsNullOrEmpty(url))
        {
            return;
        }

        int generation;
        bool startFetch;
        lock (_gate)
        {
            if (_cache.ContainsKey(url))
            {
                return; // resolved: the replay already stamped it
            }
            generation = _generation;
            startFetch = _inFlight.Add(url);
        }

        if (startFetch)
        {
            _ = FetchAsync(url, generation, onArrived);
        }
    }

    private async Task FetchAsync(string url, int generation, Action onArrived)
    {
        IImage? image = null;
        try
        {
            var resolver = Resolver;
            image = resolver is not null
                ? await resolver(url).ConfigureAwait(false)
                : await DownloadAsync(url).ConfigureAwait(false);
        }
        catch
        {
            // A resolver or download failure is silent — the placeholder stands.
        }

        _dispatcher.Dispatch(() =>
        {
            lock (_gate)
            {
                _inFlight.Remove(url);
                if (generation != _generation || image is null)
                {
                    return; // stale arrival (a new Stream started) or nothing to show
                }
                _cache[url] = image;
            }
            onArrived();
        });
    }

    /// <summary>
    /// The default downloader: HTTP(S) GET, decoded through MAUI's image pipeline.
    /// A non-absolute or non-HTTP(S) URL (<c>data:</c>, a relative path, a custom
    /// scheme) is not fetched — that is resolver territory.
    /// </summary>
    private static async Task<IImage?> DownloadAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        var bytes = await Http.GetByteArrayAsync(uri).ConfigureAwait(false);
        return Decode(bytes);
    }

    /// <summary>
    /// Decodes the bytes through the platform's image loader
    /// (<c>Microsoft.Maui.Graphics.Platform.PlatformImageLoadingService</c>). On
    /// Android the class is compiled into the referenced assembly and used directly;
    /// on the neutral TFM it is resolved at runtime (it lives in the platform
    /// assembly only) — best-effort: an unavailable loader degrades to the
    /// placeholder, never a crash.
    /// </summary>
    private static IImage? Decode(byte[] bytes)
    {
        try
        {
#if ANDROID
            IImageLoadingService loader = new Microsoft.Maui.Graphics.Platform.PlatformImageLoadingService();
#else
            if (ResolveLoader() is not { } loader)
            {
                return null;
            }
#endif
            return loader.FromStream(new MemoryStream(bytes));
        }
        catch
        {
            // An undecodable or unavailable image: the placeholder stands.
            return null;
        }
    }

    /// <summary>
    /// Runtime-resolves the platform loader on the neutral TFM (the class is not
    /// compiled into this assembly there): the Platform namespace first, then the
    /// Win2D flavor's name (the Windows assembly compiles it under its own
    /// namespace). Null when neither exists — the download silently stops fetching.
    /// </summary>
    private static IImageLoadingService? ResolveLoader()
    {
        foreach (var typeName in new[]
        {
            "Microsoft.Maui.Graphics.Platform.PlatformImageLoadingService, Microsoft.Maui.Graphics",
            "Microsoft.Maui.Graphics.Win2D.W2DImageLoadingService, Microsoft.Maui.Graphics",
        })
        {
            try
            {
                if (Type.GetType(typeName) is { } type &&
                    Activator.CreateInstance(type) is IImageLoadingService loader)
                {
                    return loader;
                }
            }
            catch
            {
                // Best-effort: try the next candidate.
            }
        }

        return null;
    }

    // The shared HttpClient for the default downloads (one client per process —
    // HttpClient is meant to be reused, not disposed per request).
    private static HttpClient? s_http;

    private static HttpClient Http => s_http ??= new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
}