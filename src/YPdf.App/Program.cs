using Avalonia;
using Velopack;

namespace YPdf.App;

internal sealed class Program {
    // Don't use any Avalonia, third-party APIs or any SynchronizationContext-reliant code before AppMain is called.
    [STAThread]
    public static void Main(string[] args) {
        VelopackApp.Build().Run();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, also used by the visual designer.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
#if DEBUG
        .WithDeveloperTools()
#endif
        .LogToTrace();
}
