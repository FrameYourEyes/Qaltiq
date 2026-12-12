using System.Threading;
using System.Windows;

namespace Qaltiq.Desktop;

public partial class App : Application
{
    private Mutex? instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        instance = new Mutex(true, @"Local\Qaltiq.Desktop.0A44D118", out var first);
        if (!first)
        {
            instance.Dispose();
            instance = null;
            Shutdown();
            return;
        }
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
}
