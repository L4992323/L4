using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace BlackHoleLauncher;

public partial class MainWindow : Window
{
    readonly AppService _service;
    Task? _webReady;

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

        StateChanged += (_, _) => FitMaximized();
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
            var core = Web.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.UserAgent += " BlackHoleLauncher/" + VersionText.Text.TrimStart('v');

            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && Catalog.IsSite(u)) core.Navigate(e.Uri);
                else OpenExternal(e.Uri);
            };
            core.DownloadStarting += OnDownloadStarting;
            core.HistoryChanged += (_, _) => BackBtn.IsEnabled = core.CanGoBack;
            core.NavigationCompleted += (_, e) =>
            {
                if (Web.Visibility != Visibility.Visible)
                {
                    Web.Visibility = Visibility.Visible;
                    SiteLoading.Visibility = Visibility.Collapsed;
                }
                if (!e.IsSuccess && e.WebErrorStatus is CoreWebView2WebErrorStatus.Disconnected
                        or CoreWebView2WebErrorStatus.CannotConnect or CoreWebView2WebErrorStatus.Timeout
                        or CoreWebView2WebErrorStatus.HostNameNotResolved)
                    ShowBanner("Sem conexão com o site da BLACK HOLE. Confira sua internet e clique em recarregar.");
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
        HideBanner();
        Select(app);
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

    void OnNeedsSite(AppItem app, Uri url, string? message)
    {
        ShowSite(url);
        if (message is not null) ShowBanner(message); else HideBanner();
    }

    void ShowSite(Uri url)
    {
        NavSite.IsChecked = true;
        Web.CoreWebView2?.Navigate(url.ToString());
    }

    void ShowBanner(string text)
    {
        SiteBannerText.Text = text;
        SiteBanner.Visibility = Visibility.Visible;
    }

    void HideBanner() => SiteBanner.Visibility = Visibility.Collapsed;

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
            SectionTitle.Text = "SITE";
            SiteTools.Visibility = Visibility.Visible;
            AppView.Visibility = Visibility.Collapsed;
            SiteHost.Visibility = Visibility.Visible;
            return;
        }
        SectionTitle.Text = app.Name;
        SiteTools.Visibility = Visibility.Collapsed;
        SiteHost.Visibility = Visibility.Collapsed;
        AppView.Visibility = Visibility.Visible;
        AppView.Show(app);
    }

    // ---------------- Barra de título ----------------

    void Back_Click(object sender, RoutedEventArgs e) { if (Web.CoreWebView2?.CanGoBack == true) Web.CoreWebView2.GoBack(); }
    void Reload_Click(object sender, RoutedEventArgs e) { HideBanner(); Web.CoreWebView2?.Reload(); }
    void Home_Click(object sender, RoutedEventArgs e) { HideBanner(); Web.CoreWebView2?.Navigate(Catalog.SiteBase); }
    void External_Click(object sender, RoutedEventArgs e) => OpenExternal(Web.CoreWebView2?.Source ?? Catalog.SiteBase);
    void Banner_Close(object sender, RoutedEventArgs e) => HideBanner();
    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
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

    void FitMaximized()
    {
        // Sem a borda do Windows, a janela maximizada passa um pouco da tela: compensa.
        Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        Root.BorderThickness = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(1);
        MaxBtn.Content = WindowState == WindowState.Maximized ? "" : "";
    }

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
