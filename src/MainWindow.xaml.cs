using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using Ellipse = System.Windows.Shapes.Ellipse;
using Path = System.IO.Path;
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
        HomeView.OpenSiteRequested += () => NavSite.IsChecked = true;
        HomeView.AppRequested += Select; // só leva à aba do app; lá fica o botão ABRIR
        AppView.WebEnvironment = async () =>
        {
            if (_webReady is not null) { try { await _webReady; } catch { } }
            return _env;
        };

        // Sempre do tamanho da área útil do monitor (até a barra de tarefas), em qualquer resolução.
        SourceInitialized += (_, _) => FitToMonitor();
        Loaded += (_, _) =>
        {
            LoadSidebarPref();
            StartHandleHints();
            // Minimizar e fechar flutuando no canto de cima, sem ocupar uma faixa da tela.
            _caption = new CaptionOverlay(this, Min_Click, Close_Click);
            _caption.Show();
        };
        // Sidebar encolhe em telas baixas (ex.: 1280x720) para os botões não se encostarem.
        SizeChanged += (_, _) =>
        {
            var s = Math.Clamp(ActualHeight / 800.0, 0.8, 1.0);
            Sidebar.LayoutTransform = s >= 1.0 ? Transform.Identity : new ScaleTransform(s, s);
        };
        StateChanged += (_, _) => { if (WindowState == WindowState.Normal) FitToMonitor(); };
        DpiChanged += (_, _) => FitToMonitor();
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(FitToMonitor);
        Activated += (_, _) =>
        {
            foreach (var a in Catalog.All) a.Refresh();
            Launch.SyncShortcuts();
            if (DateTime.UtcNow - _profileAt > TimeSpan.FromSeconds(30)) _ = RefreshProfileAsync();
        };
        // Leve: site em segundo plano (minimizado ou em outra aba) pede menos memória ao WebView2.
        StateChanged += (_, _) => UpdateWebMemory();
        Loaded += (_, _) =>
        {
            _webReady = InitWebAsync();
            _ = RefreshProfileAsync();
            HandleArgs(Environment.GetCommandLineArgs().Skip(1).ToArray());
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
                // Entrou ou saiu da conta no site: o perfil no pé da sidebar acompanha.
                var path = Uri.TryCreate(core.Source, UriKind.Absolute, out var src) ? src.AbsolutePath : "";
                if (!_profile.LoggedIn || path.StartsWith("/sair") || path == "/") _ = RefreshProfileAsync();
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
        if (sender is not NavButton nav || !IsInitialized || AppView is null || HomeView is null || SiteHost is null) return;
        var id = nav.Tag as string;
        var app = Catalog.All.FirstOrDefault(a => a.Id == id);
        HomeView.Visibility = id == "home" ? Visibility.Visible : Visibility.Collapsed;
        AppView.Visibility = app is not null ? Visibility.Visible : Visibility.Collapsed;
        // O site fica "Hidden" (não "Collapsed") fora da aba dele: continua carregado por trás.
        SiteHost.Visibility = id == "site" ? Visibility.Visible : Visibility.Hidden;
        if (app is not null) AppView.Show(app);
        if (id == "home") foreach (var a in Catalog.All) a.Refresh();
        UpdateWebMemory();
    }

    void UpdateWebMemory()
    {
        var core = Web?.CoreWebView2;
        if (core is null) return;
        var background = WindowState == WindowState.Minimized || SiteHost.Visibility != Visibility.Visible;
        try
        {
            core.MemoryUsageTargetLevel = background ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
        }
        catch { }
    }

    // ---------------- Abrir app pelo launcher (como o Riot Client) ----------------

    /// <summary>
    /// "--abrir=otimizador": o launcher aparece primeiro e depois abre o app (atalho, barra de tarefas ou o próprio app).
    /// "--aba=core": só mostra a aba (testes).
    /// </summary>
    public void HandleArgs(string[] args)
    {
        string? Arg(string name) => args.FirstOrDefault(a => a.StartsWith(name, StringComparison.OrdinalIgnoreCase))?[name.Length..];
        // "--abrir=" (atalho, barra de tarefas ou o próprio app desviando para cá) e "--aba=" só mostram a aba do app.
        // Quem abre o app é o botão ABRIR de lá: os apps HIDRA só abrem pelo launcher.
        var app = Catalog.All.FirstOrDefault(a => a.Id == (Arg("--abrir=") ?? Arg("--aba=")));
        if (app is null) return;
        Select(app);
        app.Refresh();
    }

    // ---------------- Perfil (pé da sidebar) ----------------

    record Profile(bool LoggedIn, string Name, string Avatar, string Csrf);
    Profile _profile = new(false, "", "", "");
    DateTime _profileAt;
    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Lê do topo do site quem está logado (nome e foto do Discord). Nada é guardado pelo launcher.</summary>
    async Task RefreshProfileAsync()
    {
        _profileAt = DateTime.UtcNow;
        try
        {
            var (cookie, ua) = await GetAuthAsync();
            var p = new Profile(false, "", "", "");
            if (cookie.Length > 0)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, Catalog.SiteBase + "/minha-conta");
                req.Headers.TryAddWithoutValidation("Cookie", cookie);
                if (ua.Length > 0) req.Headers.TryAddWithoutValidation("User-Agent", ua);
                using var res = await Http.SendAsync(req);
                if (res.IsSuccessStatusCode)
                {
                    var html = await res.Content.ReadAsStringAsync();
                    var csrf = Regex.Match(html, @"class=""bh-account-logout""><input type=""hidden"" name=""csrf"" value=""([^""]+)""");
                    if (csrf.Success)
                    {
                        var name = Regex.Match(html, @"class=""bh-elo-line""><b>([^<]+)</b>");
                        var pic = Regex.Match(html, @"<details class=""bh-account""><summary[^>]*><img src=""([^""]+)""");
                        p = new Profile(true,
                            name.Success ? WebUtility.HtmlDecode(name.Groups[1].Value) : "Jogador",
                            pic.Success ? WebUtility.HtmlDecode(pic.Groups[1].Value) : "",
                            WebUtility.HtmlDecode(csrf.Groups[1].Value));
                    }
                }
            }
            var changed = p.LoggedIn != _profile.LoggedIn;
            _profile = p;
            ShowProfile();
            if (changed)
                foreach (var a in Catalog.Plan) { a.Access = Access.Unknown; a.Refresh(); }
        }
        catch { /* sem internet: fica como estava */ }
    }

    void ShowProfile()
    {
        ProfileBtn.ApplyTemplate();
        var pic = (Ellipse)ProfileBtn.Template.FindName("ProfilePic", ProfileBtn);
        var glyph = (TextBlock)ProfileBtn.Template.FindName("ProfileGlyph", ProfileBtn);
        var dot = (Ellipse)ProfileBtn.Template.FindName("OnlineDot", ProfileBtn);
        ImageBrush? brush = null;
        // O WPF não lê .webp: o CDN do Discord entrega a mesma foto em .png.
        var avatar = Regex.Replace(_profile.Avatar, @"\.webp(?=\?|$)", ".png");
        if (_profile.LoggedIn && Uri.TryCreate(avatar, UriKind.Absolute, out var u) && u.Scheme == "https")
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = u;
                bmp.DecodePixelWidth = 96;
                bmp.EndInit();
                brush = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            }
            catch { }
        }
        pic.Fill = brush;
        MenuPic.Fill = brush ?? (Brush)new SolidColorBrush(Color.FromRgb(0x22, 0x18, 0x3A));
        pic.Visibility = brush is null ? Visibility.Collapsed : Visibility.Visible;
        glyph.Visibility = brush is null ? Visibility.Visible : Visibility.Collapsed;
        dot.Visibility = _profile.LoggedIn ? Visibility.Visible : Visibility.Collapsed;
        MenuName.Text = _profile.Name;
        ProfileBtn.ToolTip = _profile.LoggedIn ? _profile.Name : "Entrar com o Discord";
    }

    void Profile_Click(object sender, RoutedEventArgs e)
    {
        if (!_profile.LoggedIn) { ShowSite(new Uri(Catalog.SiteBase + "/entrar/discord?next=%2F")); return; }
        ProfileMenu.IsOpen = !ProfileMenu.IsOpen;
    }

    void MyProfile_Click(object sender, RoutedEventArgs e)
    {
        ProfileMenu.IsOpen = false;
        ShowSite(new Uri(Catalog.SiteBase + "/minha-conta"));
    }

    async void Logout_Click(object sender, RoutedEventArgs e)
    {
        ProfileMenu.IsOpen = false;
        try
        {
            // Mesmo "Sair da conta" do site (encerra a sessão lá também).
            var (cookie, ua) = await GetAuthAsync();
            using var req = new HttpRequestMessage(HttpMethod.Post, Catalog.SiteBase + "/sair")
            {
                Content = new FormUrlEncodedContent([new("csrf", _profile.Csrf)]),
            };
            req.Headers.TryAddWithoutValidation("Cookie", cookie);
            req.Headers.TryAddWithoutValidation("Origin", Catalog.SiteBase);
            req.Headers.TryAddWithoutValidation("Referer", Catalog.SiteBase + "/");
            if (ua.Length > 0) req.Headers.TryAddWithoutValidation("User-Agent", ua);
            using var _ = await Http.SendAsync(req);
        }
        catch { }
        try
        {
            var core = Web.CoreWebView2;
            if (core is not null)
                foreach (var c in await core.CookieManager.GetCookiesAsync(Catalog.SiteBase)) core.CookieManager.DeleteCookie(c);
        }
        catch { }
        await RefreshProfileAsync();
        ShowSite(new Uri(Catalog.SiteBase + "/"));
    }

    // ---------------- Pé da sidebar ----------------

    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    // ---------------- Recolher / expandir a sidebar ----------------
    // Recolhida, sobra só a alça fininha no meio da borda para abrir de novo.
    const double SidebarWide = 76, SidebarNarrow = 12;
    const string PrefsKey = Launch.RegistryKey;

    void Collapse_Click(object sender, RoutedEventArgs e)
    {
        FinishTip();
        SetSidebarCompact(!_sidebarCompact, animate: true);
    }

    bool _sidebarCompact;
    CaptionOverlay? _caption;

    void SetSidebarCompact(bool compact, bool animate)
    {
        _sidebarCompact = compact;
        CollapseBtn.ToolTip = compact ? "Abrir a barra" : "Recolher a barra";
        Sidebar.BorderThickness = compact ? new Thickness(0) : new Thickness(0, 0, 1, 0);

        var to = compact ? SidebarNarrow : SidebarWide;
        if (compact) SideContent.Visibility = Visibility.Hidden; // some antes de encolher
        if (animate)
        {
            var anim = new System.Windows.Media.Animation.DoubleAnimation(to, TimeSpan.FromMilliseconds(170))
            {
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            };
            if (!compact) anim.Completed += (_, _) => { if (!_sidebarCompact) SideContent.Visibility = Visibility.Visible; };
            Sidebar.BeginAnimation(WidthProperty, anim);
        }
        else
        {
            Sidebar.BeginAnimation(WidthProperty, null);
            Sidebar.Width = to;
            if (!compact) SideContent.Visibility = Visibility.Visible;
        }

        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(PrefsKey);
            k?.SetValue("SidebarCompact", compact ? 1 : 0, Microsoft.Win32.RegistryValueKind.DWord);
        }
        catch { }
    }

    // ---------------- Dica da alça e brilhinho ----------------

    readonly System.Windows.Threading.DispatcherTimer _shineTimer = new() { Interval = TimeSpan.FromSeconds(18) };

    void StartHandleHints()
    {
        _shineTimer.Tick += (_, _) => Shine();
        _shineTimer.Start();
        Dispatcher.BeginInvoke(Shine, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        bool shown = false;
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(PrefsKey);
            shown = k?.GetValue("HandleTipShown") is int v && v == 1;
        }
        catch { }
        if (!shown)
        {
            // Some se a janela sai da frente; volta quando ela volta (até a pessoa clicar em Entendi ou na alça).
            Deactivated += (_, _) => HandleTip.IsOpen = false;
            StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) HandleTip.IsOpen = false; };
            Activated += (_, _) => { if (!_tipDone) HandleTip.IsOpen = true; };
            HandleTip.IsOpen = true;
        }
        else _tipDone = true;
    }

    bool _tipDone;

    void HandleTipOk_Click(object sender, RoutedEventArgs e) => FinishTip();

    void FinishTip()
    {
        if (_tipDone) return;
        _tipDone = true;
        HandleTip.IsOpen = false;
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(PrefsKey);
            k?.SetValue("HandleTipShown", 1, Microsoft.Win32.RegistryValueKind.DWord);
        }
        catch { }
    }

    /// <summary>Acende e apaga a alça duas vezes, para lembrar que ela existe.</summary>
    void Shine()
    {
        if (WindowState == WindowState.Minimized || CollapseBtn.IsMouseOver) return;
        if (CollapseBtn.Template?.FindName("Shine", CollapseBtn) is not FrameworkElement shine) return;
        var a = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames();
        foreach (var (t, v) in new[] { (0.0, 0.0), (0.35, 1.0), (0.8, 0.15), (1.15, 1.0), (1.8, 0.0) })
            a.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(v, System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t))));
        shine.BeginAnimation(OpacityProperty, a);
    }

    void LoadSidebarPref()
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(PrefsKey);
            if (k?.GetValue("SidebarCompact") is int v && v == 1) SetSidebarCompact(true, animate: false);
        }
        catch { }
    }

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
