using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using System;

namespace ScrollX;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

internal sealed class App : Application
{
    // ShareX uses a custom dark variant, which keeps the native Windows caption treatment.
    private static readonly ThemeVariant CaptureDark = new("ShareXDark", ThemeVariant.Dark);

    public override void Initialize()
    {
        RequestedThemeVariant = CaptureDark;
        FluentTheme theme = new();
        theme.Palettes[ThemeVariant.Dark] = new ColorPaletteResources
        {
            Accent = Color.Parse("#09AAFF")
        };
        Styles.Add(theme);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = new ScrollingCaptureWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
