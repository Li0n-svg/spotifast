using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Windows.Widgets;

namespace SpotifastWidget;

/// <summary>
/// The Adaptive Card templates the board draws, one per widget size, and the
/// data bound into them. Templates stay fixed; only the data changes.
/// </summary>
internal static class Cards
{
    // Images are written into the templates as data URIs, so the template,
    // which the board keeps, carries them once and each data update stays a
    // few hundred bytes.
    private static readonly string Logo = Png("Logo150.png");

    public static string Template(WidgetSize size) => size switch
    {
        WidgetSize.Small => Small,
        WidgetSize.Large => Large,
        _ => Medium,
    };

    /// <summary>The card's data for one widget, or the "not running" state when <paramref name="now"/> is null.</summary>
    public static string Data(bool running, NowPlaying? now, WidgetSize size)
    {
        var data = new JsonObject
        {
            ["running"] = running,
            ["hasTrack"] = now != null,
        };
        if (now != null)
        {
            data["title"] = now.Title;
            data["artists"] = now.Artists;
            data["album"] = now.Album;
            // A local file's art is a path on disk, which the board cannot load.
            data["art"] = now.ArtUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? now.ArtUrl : "";
            data["playing"] = now.Playing;
            data["saved"] = now.Saved == true;
            if (size != WidgetSize.Small && now.DurationMs > 0)
            {
                // The small widget has no room for the clock, so it redraws only on a change.
                data["elapsed"] = Clock(Math.Min(now.PositionMs, now.DurationMs));
                data["duration"] = Clock(now.DurationMs);
            }
        }
        return data.ToJsonString();
    }

    private static string Clock(uint ms) => $"{ms / 60000}:{ms % 60000 / 1000:00}";

    /// <summary>An image from the package's Assets folder as a data URI.</summary>
    private static string Png(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Assets", name);
        return File.Exists(path) ? "data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(path)) : "";
    }

    /// <summary>
    /// A control icon for the board's theme, as an expression: dark on the
    /// light board, white on the dark one and on a host that does not say.
    /// </summary>
    private static string Themed(string name) =>
        $"if($host.isLightTheme, '{Png($"Controls/{name}-dark.png")}', '{Png($"Controls/{name}-light.png")}')";

    private static string Button(string verb, string url, string alt, int px) => $$"""
        {
          "type": "Column", "width": "auto", "verticalContentAlignment": "Center",
          "items": [{
            "type": "Image", "url": "{{url}}", "altText": "{{alt}}",
            "width": "{{px}}px", "height": "{{px}}px",
            "selectAction": { "type": "Action.Execute", "verb": "{{verb}}", "tooltip": "{{alt}}" }
          }]
        }
        """;

    private static string Controls(int px, bool like)
    {
        var buttons = new List<string>
        {
            Button("previous", $"${{{Themed("skip-back-filled")}}}", "Previous", px),
            Button("playpause", $"${{if(playing, {Themed("pause-filled")}, {Themed("play-filled")})}}", "Play or pause", px + 8),
            Button("next", $"${{{Themed("skip-forward-filled")}}}", "Next", px),
        };
        if (like)
        {
            buttons.Add(Button("like", $"${{if(saved, '{Png("Controls/heart-filled.png")}', {Themed("heart")})}}", "Like", px));
        }
        return $$"""
            {
              "type": "ColumnSet", "horizontalAlignment": "Center", "spacing": "Medium",
              "columns": [ {{string.Join(",\n", buttons)}} ]
            }
            """;
    }

    /// <summary>Spotifast closed, or open with nothing playing.</summary>
    private static string Idle(string imageSize, bool compact = false) => compact
        ? $$"""
        {
          "type": "ColumnSet", "$when": "${!hasTrack}", "height": "stretch",
          "selectAction": { "type": "Action.Execute", "verb": "open" },
          "columns": [
            { "type": "Column", "width": "auto", "verticalContentAlignment": "Center",
              "items": [ { "type": "Image", "url": "{{Logo}}", "width": "48px", "height": "48px", "altText": "Spotifast" } ] },
            { "type": "Column", "width": "stretch", "verticalContentAlignment": "Center",
              "items": [
                { "type": "TextBlock", "text": "${if(running, 'Nothing playing', 'Spotifast is not running')}", "wrap": true, "weight": "Bolder" },
                { "type": "TextBlock", "text": "Open Spotifast", "isSubtle": true, "spacing": "None" }
              ] }
          ]
        }
        """
        : $$"""
        {
          "type": "Container", "$when": "${!hasTrack}", "verticalContentAlignment": "Center", "height": "stretch",
          "items": [
            { "type": "Image", "url": "{{Logo}}", "size": "{{imageSize}}", "horizontalAlignment": "Center", "altText": "Spotifast" },
            { "type": "TextBlock", "text": "${if(running, 'Nothing playing', 'Spotifast is not running')}",
              "horizontalAlignment": "Center", "wrap": true, "isSubtle": true },
            { "type": "ActionSet", "horizontalAlignment": "Center", "actions": [
              { "type": "Action.Execute", "verb": "open", "title": "Open Spotifast" } ] }
          ]
        }
        """;

    private static string Card(string body) => $$"""
        {
          "type": "AdaptiveCard",
          "$schema": "http://adaptivecards.io/schemas/adaptive-card.json",
          "version": "1.5",
          "body": [ {{body}} ]
        }
        """;

    // Small is a short strip the width of a column: cover, names, and the two
    // controls a glance needs.
    private static readonly string Small = Card($$"""
        {{Idle("Small", compact: true)}},
        {
          "type": "ColumnSet", "$when": "${hasTrack}", "height": "stretch",
          "columns": [
            { "type": "Column", "width": "auto", "$when": "${art != ''}", "verticalContentAlignment": "Center",
              "selectAction": { "type": "Action.Execute", "verb": "show" },
              "items": [ { "type": "Image", "url": "${art}", "width": "64px", "height": "64px", "altText": "${album}" } ] },
            { "type": "Column", "width": "stretch", "verticalContentAlignment": "Center",
              "selectAction": { "type": "Action.Execute", "verb": "show" },
              "items": [
                { "type": "TextBlock", "text": "${title}", "weight": "Bolder", "maxLines": 1 },
                { "type": "TextBlock", "text": "${artists}", "isSubtle": true, "maxLines": 1, "spacing": "None" }
              ] },
            {{Button("playpause", $"${{if(playing, {Themed("pause-filled")}, {Themed("play-filled")})}}", "Play or pause", 28)}},
            {{Button("next", $"${{{Themed("skip-forward-filled")}}}", "Next", 22)}}
          ]
        }
        """);

    private static readonly string Medium = Card($$"""
        {{Idle("Medium")}},
        {
          "type": "Container", "$when": "${hasTrack}",
          "items": [
            {
              "type": "ColumnSet", "selectAction": { "type": "Action.Execute", "verb": "show" },
              "columns": [
                { "type": "Column", "width": "auto", "$when": "${art != ''}",
                  "items": [ { "type": "Image", "url": "${art}", "width": "120px", "height": "120px", "altText": "${album}" } ] },
                { "type": "Column", "width": "stretch", "verticalContentAlignment": "Center",
                  "items": [
                    { "type": "TextBlock", "text": "${title}", "weight": "Bolder", "size": "Medium", "wrap": true, "maxLines": 2 },
                    { "type": "TextBlock", "text": "${artists}", "isSubtle": true, "maxLines": 1, "spacing": "Small" },
                    { "type": "TextBlock", "text": "${album}", "isSubtle": true, "size": "Small", "maxLines": 1, "spacing": "None" },
                    { "type": "TextBlock", "$when": "${exists(duration)}", "text": "${elapsed} / ${duration}",
                      "isSubtle": true, "size": "Small", "spacing": "Small" }
                  ] }
              ]
            },
            {{Controls(26, like: true)}}
          ]
        }
        """);

    private static readonly string Large = Card($$"""
        {{Idle("Large")}},
        {
          "type": "Container", "$when": "${hasTrack}",
          "items": [
            {
              "type": "Container", "selectAction": { "type": "Action.Execute", "verb": "show" },
              "items": [
                { "type": "Image", "$when": "${art != ''}", "url": "${art}", "width": "220px", "height": "220px",
                  "horizontalAlignment": "Center", "altText": "${album}" },
                { "type": "TextBlock", "text": "${title}", "weight": "Bolder", "size": "Large", "wrap": true, "maxLines": 2,
                  "horizontalAlignment": "Center", "spacing": "Medium" },
                { "type": "TextBlock", "text": "${artists}", "isSubtle": true, "maxLines": 1, "horizontalAlignment": "Center", "spacing": "Small" },
                { "type": "TextBlock", "text": "${album}", "isSubtle": true, "size": "Small", "maxLines": 1, "horizontalAlignment": "Center", "spacing": "None" }
              ]
            },
            { "type": "TextBlock", "$when": "${exists(duration)}", "text": "${elapsed} / ${duration}",
              "size": "Small", "isSubtle": true, "horizontalAlignment": "Center", "spacing": "Small" },
            {{Controls(30, like: true)}}
          ]
        }
        """);

    /// <summary>Checks that every template is well-formed JSON; used by the --check switch.</summary>
    public static void Validate()
    {
        foreach (WidgetSize size in new[] { WidgetSize.Small, WidgetSize.Medium, WidgetSize.Large })
        {
            JsonDocument.Parse(Template(size)).Dispose();
        }
    }
}
