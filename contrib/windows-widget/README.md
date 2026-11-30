# Spotifast widget for Windows 11

A "now playing" widget for the Windows 11 Widgets board (Win+W): the cover,
song, artists and album of what Spotifast is playing, with previous,
play/pause, next and like. Clicking the cover or the names brings Spotifast
forward. It comes in three sizes:

- **Small**: a strip with the cover, song, play/pause and next.
- **Medium**: cover, song, artists, album, time, and all four controls.
- **Large**: a big cover over the same.

It follows the board's light or dark theme. When Spotifast is closed it says
so and offers to open it.

## How it works

The board only shows widgets from packaged apps, so the widget is a small
MSIX-packaged program of its own (`SpotifastWidget.exe`), not part of
`spotifast.exe`. The board starts it when a Spotifast widget is pinned and
ends it when the last one is removed.

It reads Spotifast through the same local control channel the `spotifast`
command-line controls use (`src/single_instance.rs`): once a second while a
widget is on screen it asks for the `nowplaying` snapshot, and the buttons
send `playpause`, `previous`, `next` and `save-toggle`. Nothing leaves the
computer; the cover comes from the Spotify image address Spotifast already
has. While the board is closed the widget does no work.

It follows the installed copy of Spotifast. A portable copy keeps a channel
of its own, which the widget does not see.

## Install

You need Windows 11, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0),
and Developer Mode (Settings > System > For developers), because the package
is registered from its build folder instead of being signed.

In PowerShell, from this folder:

```powershell
.\install.ps1
```

The script installs the Windows App SDK 1.8 runtime with winget if it is
missing, builds the widget, registers it, and restarts the board. Then open
the board, choose **+**, and add **Spotifast**.

To remove it: `.\install.ps1 -Remove`.

Visual Studio works too: open `SpotifastWidget.csproj` with the "Windows
application development" workload and deploy it (Build > Deploy).

## Files

- `Package.appxmanifest`: the package, its COM server, and the widget
  definition the board lists.
- `WidgetProvider.cs`: the board's callbacks; reads Spotifast and pushes cards.
- `Cards.cs`: the Adaptive Card templates for each size.
- `SpotifastClient.cs`: the control channel client, and starting Spotifast.
- `Assets/`: the logo and control icons, drawn from `assets/icons` and
  `packaging/icons/spotifast.svg`.
