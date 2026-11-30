using System.Runtime.InteropServices;
using Microsoft.Windows.Widgets;
using Microsoft.Windows.Widgets.Providers;

namespace SpotifastWidget;

/// <summary>
/// The board's view of Spotifast: one or more "now playing" widgets. While
/// any of them is on screen it reads Spotifast's snapshot every second and
/// sends a widget new data only when what it shows has changed.
/// </summary>
[ComVisible(true)]
[Guid("91edd114-8a37-442d-b864-0a3d4e5022fb")]
internal sealed class WidgetProvider : IWidgetProvider, IDisposable
{
    /// <summary>Must match the class id in Package.appxmanifest.</summary>
    public static readonly Guid ClassId = new("91edd114-8a37-442d-b864-0a3d4e5022fb");

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private sealed class Widget(WidgetSize size)
    {
        public WidgetSize Size = size;
        public bool Active;
        /// <summary>The template and data last sent, so unchanged ones are not resent.</summary>
        public string? Template;
        public string? Data;
    }

    private readonly object gate = new();
    private readonly object refreshing = new();
    /// <summary>The song last read, under <see cref="refreshing"/>.</summary>
    private NowPlaying? shown;
    private readonly Dictionary<string, Widget> widgets = [];
    private readonly ManualResetEvent empty = new(false);
    private readonly Timer timer;

    public WidgetProvider()
    {
        timer = new Timer(_ => Refresh(), null, Timeout.Infinite, Timeout.Infinite);
        // Widgets pinned before this process started: the board does not
        // create them again. The list is null, not empty, when there are none.
        foreach (WidgetInfo info in WidgetManager.GetDefault().GetWidgetInfos() ?? [])
        {
            widgets[info.WidgetContext.Id] = new Widget(info.WidgetContext.Size)
            {
                Active = info.WidgetContext.IsActive,
            };
        }
        Schedule();
    }

    public void WaitUntilEmpty() => empty.WaitOne();

    public void CreateWidget(WidgetContext context)
    {
        lock (gate)
        {
            widgets[context.Id] = new Widget(context.Size) { Active = true };
        }
        Refresh();
        Schedule();
    }

    public void DeleteWidget(string widgetId, string customState)
    {
        lock (gate)
        {
            widgets.Remove(widgetId);
            if (widgets.Count == 0)
            {
                empty.Set();
            }
        }
        Schedule();
    }

    public void OnActionInvoked(WidgetActionInvokedArgs args)
    {
        string? verb = args.Verb switch
        {
            "playpause" or "next" or "previous" or "show" => args.Verb,
            "like" => "save-toggle",
            _ => null,
        };
        if (args.Verb == "open" || (verb != null && !SpotifastClient.Command(verb)))
        {
            // Not running yet: start it, and the widget catches up once it answers.
            SpotifastClient.Launch();
            return;
        }
        // Spotifast shows the result of a control at once; read it back now
        // rather than at the next tick.
        Thread.Sleep(100);
        Refresh();
    }

    public void OnWidgetContextChanged(WidgetContextChangedArgs args)
    {
        lock (gate)
        {
            if (widgets.TryGetValue(args.WidgetContext.Id, out Widget? widget))
            {
                widget.Size = args.WidgetContext.Size;
            }
        }
        Refresh();
    }

    public void Activate(WidgetContext context)
    {
        lock (gate)
        {
            if (!widgets.TryGetValue(context.Id, out Widget? widget))
            {
                widget = widgets[context.Id] = new Widget(context.Size);
            }
            widget.Active = true;
            widget.Size = context.Size;
            // The board may have dropped the card while the widget was hidden.
            widget.Template = null;
            widget.Data = null;
        }
        Refresh();
        Schedule();
    }

    public void Deactivate(string widgetId)
    {
        lock (gate)
        {
            if (widgets.TryGetValue(widgetId, out Widget? widget))
            {
                widget.Active = false;
            }
        }
        Schedule();
    }

    /// <summary>Ticks only while a widget is on screen; a closed board costs nothing.</summary>
    private void Schedule()
    {
        bool any;
        lock (gate)
        {
            any = widgets.Values.Any(widget => widget.Active);
        }
        timer.Change(any ? Interval : Timeout.InfiniteTimeSpan, any ? Interval : Timeout.InfiniteTimeSpan);
    }

    private void Refresh()
    {
        // A tick and a button press may land together; one read serves both.
        lock (refreshing)
        {
            try
            {
                RefreshLocked();
            }
            catch (Exception)
            {
                // The timer runs this; an exception escaping it would end the
                // process and blank every widget. The next tick tries again.
            }
        }
    }

    private void RefreshLocked()
    {
        string? snapshot = SpotifastClient.ReadNowPlaying();
        NowPlaying? now = Steady(snapshot == null ? null : NowPlaying.Parse(snapshot));
        string art = now == null ? "" : Covers.Get(now.ArtUrl);
        string data = Cards.Data(snapshot != null, now, art);
        var updates = new List<WidgetUpdateRequestOptions>();
        lock (gate)
        {
            foreach ((string id, Widget widget) in widgets)
            {
                if (!widget.Active)
                {
                    continue;
                }
                string template = Cards.Template(widget.Size);
                if (template == widget.Template && data == widget.Data)
                {
                    continue;
                }
                var update = new WidgetUpdateRequestOptions(id) { Data = data };
                if (template != widget.Template)
                {
                    update.Template = template;
                }
                widget.Template = template;
                widget.Data = data;
                updates.Add(update);
            }
        }
        foreach (WidgetUpdateRequestOptions update in updates)
        {
            try
            {
                WidgetManager.GetDefault().UpdateWidget(update);
            }
            catch (COMException)
            {
                // The widget went away between the read and the update.
            }
        }
    }

    /// <summary>
    /// Holds what Spotifast has not looked up yet for the same song: a heart
    /// that turns "unknown" for a moment, or a cover not yet found, would
    /// otherwise redraw the card twice for nothing.
    /// </summary>
    private NowPlaying? Steady(NowPlaying? now)
    {
        NowPlaying? before = shown;
        if (now != null && before != null && now.Title == before.Title && now.Artists == before.Artists && now.Album == before.Album)
        {
            now = now with
            {
                Saved = now.Saved ?? before.Saved,
                ArtUrl = now.ArtUrl.Length > 0 ? now.ArtUrl : before.ArtUrl,
            };
        }
        shown = now;
        return now;
    }

    public void Dispose()
    {
        timer.Dispose();
        empty.Dispose();
    }
}
