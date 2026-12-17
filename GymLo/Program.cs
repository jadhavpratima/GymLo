using Avalonia;
using System;
using System.Threading;

namespace GymLo;

class Program
{
    private static Mutex? _singleInstanceMutex;

    // Initialization code.
    [STAThread]
    public static void Main(string[] args)
    {
        const string mutexName =
            "GYMLO_SINGLE_INSTANCE";

        _singleInstanceMutex =
            new Mutex(
                true,
                mutexName,
                out bool createdNew);

        if (!createdNew)
        {
            return;
        }

        try
        {
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            _singleInstanceMutex.ReleaseMutex();
            _singleInstanceMutex.Dispose();
        }
    }

    // Avalonia configuration.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}