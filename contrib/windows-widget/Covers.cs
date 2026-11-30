using System.Net.Http;

namespace SpotifastWidget;

/// <summary>
/// Covers fetched once and handed to the board as data URIs. Every card
/// update redraws the whole card; with a web address the board loads the
/// cover again each time and it blinks, while a data URI draws at once.
/// </summary>
internal static class Covers
{
    /// <summary>Enough for the songs either side of the playing one.</summary>
    private const int Kept = 8;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private static readonly Dictionary<string, string> Cache = [];
    private static readonly Queue<string> Order = new();

    /// <summary>
    /// The cover at <paramref name="url"/> as a data URI, fetching it the first
    /// time; the address itself when the fetch fails, and "" for no https cover
    /// (a local file's art is a path on disk, which the board cannot load).
    /// </summary>
    public static string Get(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return "";
        }
        lock (Cache)
        {
            if (Cache.TryGetValue(url, out string? cached))
            {
                return cached;
            }
        }
        try
        {
            using HttpResponseMessage response = Http.GetAsync(url).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            string type = response.Content.Headers.ContentType?.MediaType ?? "image/jpeg";
            byte[] bytes = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            string uri = $"data:{type};base64,{Convert.ToBase64String(bytes)}";
            lock (Cache)
            {
                if (Cache.TryAdd(url, uri))
                {
                    Order.Enqueue(url);
                    while (Order.Count > Kept)
                    {
                        Cache.Remove(Order.Dequeue());
                    }
                }
            }
            return uri;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return url;
        }
    }
}
