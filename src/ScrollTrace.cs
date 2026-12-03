using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace ScrollX;

internal static class ScrollTrace
{
    internal const uint WheelTag = 0x53435258;
    private static readonly string DirectoryPath = AppContext.BaseDirectory;
    private static readonly string LogPath = Path.Combine(DirectoryPath, "scroll-trace.log");
    private static readonly object Gate = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    internal static readonly bool Enabled = File.Exists(Path.Combine(DirectoryPath, "scroll-trace.enabled"));

    internal static void Write(FormattableString message)
    {
        if (!Enabled)
        {
            return;
        }

        try
        {
            lock (Gate)
            {
                string elapsed = Clock.Elapsed.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture);
                File.AppendAllText(LogPath, $"{elapsed} {message.ToString(CultureInfo.InvariantCulture)}{Environment.NewLine}");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
