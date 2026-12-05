using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Windows.Media.Control;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

/// What Spotifast publishes to Windows' media controls. Event driven; all state lives on the UI thread.
sealed class Media
{
    public string Title = "", Artist = "";
    public Bitmap? Cover;
    public bool Playing, Active;
    public event Action? Changed;

    readonly Control ui;
    readonly Timer settle = new() { Interval = 1500 };
    GlobalSystemMediaTransportControlsSessionManager? manager;
    Session? session;
    DateTime holdUntil;
    int generation;
    byte[]? coverBytes;
    bool pendingArt;

    public Media(Control control)
    {
        ui = control;
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            if (!pendingArt) return;
            pendingArt = false;
            SetCover(null, null);
            Changed?.Invoke();
        };
    }

    public async Task Start()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += (_, _) => Post(Attach);
        Attach();
    }

    void Post(Action a)
    {
        try { if (ui.IsHandleCreated) ui.BeginInvoke(a); } catch (InvalidOperationException) { }
    }

    void SetCover(Bitmap? b, byte[]? bytes)
    {
        Cover?.Dispose();
        Cover = b;
        coverBytes = bytes;
    }

    static bool Ours(string id) => id.Contains("spotifast", StringComparison.OrdinalIgnoreCase);

    void Attach()
    {
        Session? found = null;
        try
        {
            foreach (var x in manager!.GetSessions())
                if (Ours(x.SourceAppUserModelId)) found = x;
        }
        catch (Exception) { }
        if (session != null)
        {
            session.MediaPropertiesChanged -= OnProps;
            session.PlaybackInfoChanged -= OnPlayback;
        }
        session = found;
        if (session == null)
        {
            generation++;
            pendingArt = false;
            if (!Active && Cover == null) return;
            Active = Playing = false;
            Title = Artist = "";
            SetCover(null, null);
            Changed?.Invoke();
            return;
        }
        session.MediaPropertiesChanged += OnProps;
        session.PlaybackInfoChanged += OnPlayback;
        ReadPlayback();
        _ = Load();
    }

    void OnProps(Session a, MediaPropertiesChangedEventArgs b) => Post(() => _ = Load());
    void OnPlayback(Session a, PlaybackInfoChangedEventArgs b) => Post(ReadPlayback);

    void ReadPlayback()
    {
        if (session == null) return;
        try
        {
            bool p = session.GetPlaybackInfo().PlaybackStatus == Status.Playing;
            if (p == Playing || DateTime.UtcNow < holdUntil) return;
            Playing = p;
            Changed?.Invoke();
        }
        catch (Exception) { }
    }

    async Task Load()
    {
        int g = ++generation;
        var from = session;
        if (from == null) return;
        string title, artist;
        byte[]? bytes = null;
        try
        {
            var p = await from.TryGetMediaPropertiesAsync();
            title = p.Title ?? "";
            artist = p.Artist ?? "";
            if (p.Thumbnail != null)
            {
                try
                {
                    using var st = await p.Thumbnail.OpenReadAsync();
                    using var ms = new MemoryStream();
                    await st.AsStreamForRead().CopyToAsync(ms);
                    if (ms.Length > 0) bytes = ms.ToArray();
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { return; }
        if (g != generation || from != session) return;

        // The same picture sent again is left alone, so nothing is redrawn for it.
        bool same = bytes != null && coverBytes != null && bytes.AsSpan().SequenceEqual(coverBytes);
        Bitmap? art = null;
        if (bytes != null && !same)
        {
            try
            {
                using var ms = new MemoryStream(bytes);
                using var im = Image.FromStream(ms);
                art = Scale(im);
            }
            catch (Exception) { bytes = null; }
        }
        bool changed = false;
        bool active = title.Length > 0;
        if (title != Title || artist != Artist || active != Active)
        {
            // A new song keeps the old picture for a moment rather than blinking a placeholder.
            if (bytes == null && Cover != null) { pendingArt = true; settle.Stop(); settle.Start(); }
            Title = title;
            Artist = artist;
            Active = active;
            changed = true;
        }
        if (bytes != null) pendingArt = false;
        if (art != null) { SetCover(art, bytes); changed = true; }
        if (changed) Changed?.Invoke();
    }

    static Bitmap Scale(Image im)
    {
        var b = new Bitmap(128, 128, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(b);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        int m = Math.Min(im.Width, im.Height);
        g.DrawImage(im, new Rectangle(0, 0, 128, 128), (im.Width - m) / 2, (im.Height - m) / 2, m, m, GraphicsUnit.Pixel);
        return b;
    }

    /// Shows the result at once and ignores older answers until the player has caught up.
    public async void Toggle()
    {
        if (session == null) return;
        Playing = !Playing;
        holdUntil = DateTime.UtcNow.AddSeconds(1.5);
        Changed?.Invoke();
        try
        {
            if (Playing) await session.TryPlayAsync(); else await session.TryPauseAsync();
        }
        catch (Exception) { }
        await Task.Delay(1600);
        ReadPlayback();
    }

    public async void Next() { try { if (session != null) await session.TrySkipNextAsync(); } catch (Exception) { } }
    public async void Previous() { try { if (session != null) await session.TrySkipPreviousAsync(); } catch (Exception) { } }
}
