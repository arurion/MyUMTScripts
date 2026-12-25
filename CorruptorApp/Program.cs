using System;
using Avalonia;

namespace UndertaleCorruptor
{
    internal static class Program
    {
        public static string[] StartupArgs { get; private set; } = Array.Empty<string>();

        [STAThread]
        public static int Main(string[] args)
        {
            if (Cli.IsCliInvocation(args))
                return Cli.Run(args);

            StartupArgs = args;
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();
    }
}
