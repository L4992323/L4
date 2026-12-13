using System.IO;
using System.Windows;

namespace BlackHoleLauncher;

public partial class App : Application
{
    const string InstanceName = "BlackHoleLauncher.UmaJanelaSo";
    Mutex? _mutex;
    EventWaitHandle? _wake;

    /// <summary>Pedido deixado por outra cópia do launcher (ex.: atalho "--abrir=otimizador") para a janela aberta.</summary>
    static string RequestFile => Path.Combine(AppService.DataDir, "pedido.txt");

    protected override void OnStartup(StartupEventArgs e)
    {
        // Uma janela só: abrir de novo traz a que já está aberta para a frente (e repassa o pedido).
        _mutex = new Mutex(true, InstanceName, out var first);
        if (!first)
        {
            try
            {
                Directory.CreateDirectory(AppService.DataDir);
                File.WriteAllLines(RequestFile, e.Args);
            }
            catch { }
            try { EventWaitHandle.OpenExisting(InstanceName + ".Acordar").Set(); } catch { }
            Shutdown();
            return;
        }
        try { File.Delete(RequestFile); } catch { }
        _wake = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Acordar");
        var thread = new Thread(() =>
        {
            while (_wake.WaitOne())
                Dispatcher.BeginInvoke(() =>
                {
                    if (MainWindow is not MainWindow win) return;
                    win.BringToFront();
                    string[] args = [];
                    try { args = File.ReadAllLines(RequestFile); File.Delete(RequestFile); } catch { }
                    win.HandleArgs(args);
                });
        }) { IsBackground = true };
        thread.Start();

        Launch.RegisterLauncherPath();

        base.OnStartup(e);
        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }
}
