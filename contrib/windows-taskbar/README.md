# Spotifast taskbar strip (Windows)

A small companion program, `SpotifastTaskbar.exe`, that shows the playing
song's cover, title and controls in the taskbar spot of the Windows Widgets
button. It is a layered child window of the taskbar, so it follows auto-hide
and full screen, and each frame replaces the last at once without flicker. It
reads and controls Spotifast through Windows' media controls.

Spotifast starts it from Settings > Appearance > Now playing on the taskbar
when it sits beside `spotifast.exe`.

Build: `dotnet publish -c Release -o out` (needs the .NET 10 desktop runtime to run).
