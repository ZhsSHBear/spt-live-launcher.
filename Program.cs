using Avalonia;

namespace SptLauncher;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // лаунчер уже запущен (например, свёрнут в трей) — показываем его окно и выходим
        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.SignalExisting();
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
