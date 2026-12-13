using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;

namespace BlackHoleLauncher;

public partial class MainWindow : Window
{
    readonly AppService _service;
    Task? _webReady;
    CoreWebView2Environment? _env;

    public MainWindow()
    {
        InitializeComponent();

        var v = Assembly.GetExecutingAssembly().GetName().Version;
        if (v is not null) VersionText.Text = $"v{v.Major}.{v.Minor}.{v.Build}";

        Bind(NavOpt, Catalog.Optimizer);
        Bind(NavCore, Catalog.Core);
        Bind(NavAc, Catalog.AntiCheat);

        _service = new AppService(GetAuthAsync);
        _service.NeedsSite += OnNeedsSite;
        AppView.Service = _service;
        AppView.OpenSiteRequested += app => ShowSite(new Uri(Catalog.SiteBase + app.PagePath));
        AppView.WebEnvironment = async () =>
        {
            if (_webReady is not null) { try { await _webReady; } catch { } }
            return _env;
        };

        // Sempre do tamanho da área útil do monitor (até a barra de tarefas), em qualquer resolução.
        SourceInitialized += (_, _) => FitToMonitor();
        // Sidebar encolhe em telas baixas (ex.: 1280x720) para os botões não se encostarem.
        SizeChanged += (_, _) =>
        {
            var s = Math.Clamp(ActualHeight / 800.0, 0.8, 1.0);
            Sidebar.LayoutTransform = s >= 1.0 ? Transform.Identity : new ScaleTransform(s, s);
        };
        StateChanged += (_, _) => { if (WindowState == WindowState.Normal) FitToMonitor(); };
        DpiChanged += (_, _) => FitToMonitor();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(FitToMonitor);
        Activated += (_, _) => { foreach (var a in Catalog.All) a.Refresh(); };
        Loaded += (_, _) =>
        {
            _webReady = InitWebAsync();
            // "--aba=core" abre direto num app (atalhos e testes).
            var aba = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--aba=", StringComparison.OrdinalIgnoreCase));
            var start = Catalog.All.FirstOrDefault(a => a.Id == aba?[6..]);
            if (start is not null) Select(start);
        };
    }

    static void Bind(NavButton nav, AppItem app)
    {
        nav.Label = app.Label;
        nav.Icon = app.IconSource;
        nav.Accent = app.AccentBrush;
        nav.Glow = app.Accent;
        app.Refresh();
        nav.Badge = app.IsInstalled;
        app.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppItem.State)) nav.Badge = app.IsInstalled;
        };
    }

    // ---------------- Site embutido ----------------

    async Task InitWebAsync()
    {
        try
        {
            CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            SiteLoadingText.Text = "Falta o Microsoft Edge WebView2 neste Windows (o Windows 11 já vem com ele).\n" +
                                   "Instale pelo link que abriu no navegador e abra o launcher de novo.\n" +
                                   "Os botões de BAIXAR dos apps continuam funcionando.";
            OpenExternal("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
            return;
        }

        try
        {
            Web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 6, 3, 11);
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(AppService.DataDir, "WebView2"));
            await Web.EnsureCoreWebView2Async(env);
            _env = env;
            var core = Web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            // Sem zoom (dono, 13 Dez): Ctrl+roda, Ctrl+/Ctrl- e pinça não mudam o tamanho da página.
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPinchZoomEnabled = false;
            Web.ZoomFactor = 1.0;
            Web.ZoomFactorChanged += (_, _) => { if (Web.ZoomFactor != 1.0) Web.ZoomFactor = 1.0; };
            core.Settings.UserAgent += " BlackHoleLauncher/" + VersionText.Text.TrimStart('v');

            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && Catalog.IsSite(u)) core.Navigate(e.Uri);
                else OpenExternal(e.Uri);
            };
            core.DownloadStarting += OnDownloadStarting;
            core.NavigationCompleted += (_, e) =>
            {
                if (Web.Visibility != Visibility.Visible)
                {
                    Web.Visibility = Visibility.Visible;
                    SiteLoading.Visibility = Visibility.Collapsed;
                }
            };
            Web.Visibility = Visibility.Hidden;
            core.Navigate(Catalog.SiteBase);
        }
        catch (Exception ex)
        {
            SiteLoadingText.Text = "Não deu para abrir o site dentro do launcher: " + ex.Message;
        }
    }

    /// <summary>Botão "Baixar" do próprio site (ou volta do login): o launcher assume o download e instala.</summary>
    void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        if (!Uri.TryCreate(e.DownloadOperation.Uri, UriKind.Absolute, out var u) || !Catalog.IsSite(u)) return;
        var app = Catalog.ByDownloadPath(u.AbsolutePath);
        if (app is null) return;
        e.Cancel = true;
        Select(app);
        if (app.RequiresCode) return; // anti-cheat: só com o código do campeonato
        _ = _service.InstallAsync(app);
    }

    async Task<(string, string)> GetAuthAsync()
    {
        if (_webReady is not null) { try { await _webReady; } catch { } }
        var core = Web.CoreWebView2;
        if (core is null) return ("", "");
        var cookies = await core.CookieManager.GetCookiesAsync(Catalog.SiteBase);
        var header = string.Join("; ", cookies.Select(c => $"{c.Name}={c.Value}"));
        return (header, core.Settings.UserAgent);
    }

    void OnNeedsSite(AppItem app, Uri url)
    {
        // Otimizador sem plano (ou sem login): a compra abre na própria aba do Otimizador.
        if (app.RequiresPlan) { Select(app); AppView.OpenShop(); return; }
        ShowSite(url);
    }

    void ShowSite(Uri url)
    {
        NavSite.IsChecked = true;
        Web.CoreWebView2?.Navigate(url.ToString());
    }

    // ---------------- Sidebar ----------------

    void Select(AppItem app)
    {
        var nav = app == Catalog.Optimizer ? NavOpt : app == Catalog.Core ? NavCore : NavAc;
        nav.IsChecked = true;
    }

    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not NavButton nav || !IsInitialized || AppView is null) return;
        var id = nav.Tag as string;
        var app = Catalog.All.FirstOrDefault(a => a.Id == id);
        if (app is null)
        {
            ReloadBtn.Visibility = Visibility.Visible;
            AppView.Visibility = Visibility.Collapsed;
            SiteHost.Visibility = Visibility.Visible;
            return;
        }
        ReloadBtn.Visibility = Visibility.Collapsed;
        SiteHost.Visibility = Visibility.Collapsed;
        AppView.Visibility = Visibility.Visible;
        AppView.Show(app);
    }

    // ---------------- Pé da sidebar ----------------

    void Reload_Click(object sender, RoutedEventArgs e) => Web.CoreWebView2?.Reload();
    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        var busy = Catalog.All.FirstOrDefault(a => a.State == AppState.Downloading);
        if (busy is not null &&
            MessageBox.Show(this, $"O {busy.Name} ainda está baixando. Fechar e cancelar o download?", "BLACK HOLE",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }
        foreach (var a in Catalog.All) _service.Cancel(a);
        base.OnClosing(e);
    }

    /// <summary>Encaixa a janela na área útil do monitor onde ela está (pixels reais, vale para qualquer escala).</summary>
    void FitToMonitor()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2 /* o mais próximo */), ref info)) return;
        var r = info.Work;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        // Teste de outros monitores: "--simular=1366x768" abre nesse tamanho em pixels.
        var sim = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--simular=", StringComparison.OrdinalIgnoreCase));
        if (sim is not null && sim[10..].Split('x') is [var sw, var sh] && int.TryParse(sw, out var iw) && int.TryParse(sh, out var ih))
            (w, h) = (iw, ih);
        SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, w, h, 0x0004 | 0x0010 /* sem ordem, sem foco */);
    }

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect Monitor; public Rect Work; public uint Flags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        Topmost = true;
        Topmost = false;
    }

    static void OpenExternal(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != "https" && u.Scheme != "http")) return;
        try { Process.Start(new ProcessStartInfo(u.ToString()) { UseShellExecute = true }); } catch { }
    }
}
