using System.Reflection;
using System.Windows;

namespace CalendarCR;

public partial class App : Application
{
    private EventWaitHandle? activation;
    private RegisteredWaitHandle? listener;
    internal bool IsSessionEnding { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (Assembly.GetEntryAssembly() != typeof(App).Assembly) return;

        bool login = e.Args.Contains("--login");
        activation = DesktopSettings.ActivationSignal(DesktopSettings.DataDirectory, out bool first);
        if (!first)
        {
            if (!login) activation.Set();
            Shutdown();
            return;
        }

        var window = new MainWindow();
        MainWindow = window;
        listener = ThreadPool.RegisterWaitForSingleObject(activation,
            (_, _) => Dispatcher.BeginInvoke(window.RestoreDesktop), null, Timeout.Infinite, false);
        window.StartDesktop(login);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        listener?.Unregister(null);
        activation?.Dispose();
        base.OnExit(e);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        IsSessionEnding = !e.Cancel;
    }
}
