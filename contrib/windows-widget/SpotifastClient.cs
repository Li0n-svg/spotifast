using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Win32;

namespace SpotifastWidget;

/// <summary>What Spotifast's <c>nowplaying</c> read reports.</summary>
internal sealed record NowPlaying(
    bool Playing,
    string Title,
    string Artists,
    string Album,
    uint PositionMs,
    uint DurationMs,
    string ArtUrl,
    bool? Saved)
{
    /// <summary>
    /// Reads the tab-separated snapshot: state, title, artists, album,
    /// position_ms, duration_ms, volume, shuffle, repeat, art_url, saved,
    /// device. <c>null</c> for <c>stopped</c> or anything unreadable.
    /// </summary>
    public static NowPlaying? Parse(string snapshot)
    {
        string[] f = snapshot.Split('\t');
        if (f.Length < 6 || (f[0] != "playing" && f[0] != "paused"))
        {
            return null;
        }
        string Field(int i) => i < f.Length ? f[i] : "";
        uint.TryParse(Field(4), out uint position);
        uint.TryParse(Field(5), out uint duration);
        bool? saved = Field(10) switch
        {
            "yes" => true,
            "no" => false,
            _ => null,
        };
        return new NowPlaying(f[0] == "playing", f[1], f[2], f[3], position, duration, Field(9), saved);
    }
}

/// <summary>
/// Talks to the running Spotifast over its single-instance channel
/// (src/single_instance.rs): on Windows a loopback port that answers only
/// requests carrying the token the app writes beside its lock.
/// </summary>
internal static class SpotifastClient
{
    private const string Prefix = "spotifast:";
    private const string NowReply = "now ";

    /// <summary>
    /// The installed copy's slot, <c>%LOCALAPPDATA%\paolino\spotifast\data\instance</c>.
    /// A portable copy keeps a scoped slot of its own, which the widget does not follow.
    /// </summary>
    private static string KeyFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "paolino", "spotifast", "data", "instance", "instance.key");

    /// <summary>The snapshot line, or <c>null</c> when Spotifast is not running.</summary>
    public static string? ReadNowPlaying()
    {
        string? reply = Send("nowplaying");
        return reply != null && reply.StartsWith(NowReply, StringComparison.Ordinal)
            ? reply[NowReply.Length..]
            : null;
    }

    /// <summary>Sends a command verb such as <c>playpause</c>; false when nobody answered.</summary>
    public static bool Command(string verb) => Send(verb) == "ok";

    private static string? Send(string verb)
    {
        try
        {
            string[] key = File.ReadAllLines(KeyFile);
            if (key.Length < 2 || !int.TryParse(key[0], out int port))
            {
                return null;
            }
            using var client = new TcpClient();
            client.SendTimeout = 1000;
            client.ReceiveTimeout = 2000;
            if (!client.ConnectAsync(IPAddress.Loopback, port).Wait(500))
            {
                return null;
            }
            using NetworkStream stream = client.GetStream();
            byte[] request = Encoding.UTF8.GetBytes($"{key[1]}\n{Prefix}{verb}\n");
            stream.Write(request);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? line = reader.ReadLine();
            return line != null && line.StartsWith(Prefix, StringComparison.Ordinal)
                ? line[Prefix.Length..]
                : null;
        }
        catch (Exception e) when (e is IOException or SocketException or UnauthorizedAccessException or AggregateException)
        {
            // Not running, or a stale key left by a copy that ended.
            return null;
        }
    }

    /// <summary>Starts Spotifast, which comes forward if it is already running.</summary>
    public static void Launch()
    {
        string? exe = InstalledExe();
        if (exe == null)
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
        }
    }

    /// <summary>
    /// Where the Windows Installer package put spotifast.exe (the folder it
    /// records under HKCU\Software\Spotifast\Installer), else its default folder.
    /// </summary>
    private static string? InstalledExe()
    {
        var folders = new List<string>();
        if (Registry.CurrentUser.OpenSubKey(@"Software\Spotifast\Installer")?.GetValue("InstallFolder") is string recorded)
        {
            folders.Add(recorded);
        }
        folders.Add(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Spotifast"));
        return folders
            .Select(folder => Path.Combine(folder, "spotifast.exe"))
            .FirstOrDefault(File.Exists);
    }
}
