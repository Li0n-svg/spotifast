using System.Net.Http;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace SpotifastWidget;

/// <summary>
/// Covers fetched once and handed to the board as data URIs. Every card
/// update redraws the whole card; with a web address the board loads the
/// cover again each time and it blinks, while a data URI draws at once.
/// </summary>
internal static class Covers
{
    /// <summary>
    /// The largest cover a card draws, in pixels. Spotifast reports the 640px
    /// cover; the board decodes the image again on every redraw, and a small
    /// one comes back fast enough not to blink.
    /// </summary>
    private const uint Side = 260;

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
            try
            {
                bytes = Shrink(bytes);
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException)
            {
                // Not an image Windows can scale: send it as it came.
            }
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

    /// <summary>Scales an image down to <see cref="Side"/> on its long edge, in its own format.</summary>
    private static byte[] Shrink(byte[] image)
    {
        using var input = new InMemoryRandomAccessStream();
        input.WriteAsync(image.AsBuffer()).AsTask().GetAwaiter().GetResult();
        input.Seek(0);
        BitmapDecoder decoder = BitmapDecoder.CreateAsync(input).AsTask().GetAwaiter().GetResult();
        uint longest = Math.Max(decoder.PixelWidth, decoder.PixelHeight);
        if (longest <= Side)
        {
            return image;
        }
        using var output = new InMemoryRandomAccessStream();
        BitmapEncoder encoder = BitmapEncoder.CreateForTranscodingAsync(output, decoder).AsTask().GetAwaiter().GetResult();
        encoder.BitmapTransform.ScaledWidth = (uint)Math.Round(decoder.PixelWidth * (double)Side / longest);
        encoder.BitmapTransform.ScaledHeight = (uint)Math.Round(decoder.PixelHeight * (double)Side / longest);
        encoder.BitmapTransform.InterpolationMode = BitmapInterpolationMode.Fant;
        encoder.FlushAsync().AsTask().GetAwaiter().GetResult();
        var result = new byte[output.Size];
        output.Seek(0);
        using var reader = new DataReader(output.GetInputStreamAt(0));
        reader.LoadAsync((uint)output.Size).AsTask().GetAwaiter().GetResult();
        reader.ReadBytes(result);
        return result;
    }
}
