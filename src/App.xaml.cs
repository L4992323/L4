using System.Windows;

namespace BlackHoleLauncher;

public partial class App : Application
{
    const string InstanceName = "BlackHoleLauncher.UmaJanelaSo";
    Mutex? _mutex;
    EventWaitHandle? _wake;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Uma janela só: abrir de novo traz a que já está aberta para a frente.
        _mutex = new Mutex(true, InstanceName, out var first);
        if (!first)
        {
            try { EventWaitHandle.OpenExisting(InstanceName + ".Acordar").Set(); } catch { }
            Shutdown();
            return;
        }
        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Acordar");
        var thread = new Thread(() =>
        {
            while (_wake.WaitOne())
                Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.BringToFront());
        }) { IsBackground = true };
        thread.Start();

        base.OnStartup(e);
        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }
}
