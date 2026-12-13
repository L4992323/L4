using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace BlackHoleLauncher;

public partial class AppPage : UserControl
{
    public AppService? Service { get; set; }
    /// <summary>O mesmo ambiente do site: mesmo login (cookies) na compra.</summary>
    public Func<Task<CoreWebView2Environment?>>? WebEnvironment { get; set; }
    public event Action<AppItem>? OpenSiteRequested;

    readonly DispatcherTimer _purchaseWatch = new() { Interval = TimeSpan.FromSeconds(4) };
    bool _shopReady;
    bool _checking;
    bool _waitingPurchase; // a compra abriu sem plano: volta sozinho quando confirmar

    public AppPage()
    {
        InitializeComponent();
        _purchaseWatch.Tick += async (_, _) => await CheckAccessAsync(fromShop: true);
    }

    AppItem? Item => DataContext as AppItem;

    /// <summary>Troca de app com uma entrada suave (texto sobe, arte desliza).</summary>
    public void Show(AppItem item)
    {
        CloseShop();
        DataContext = item;
        item.Refresh();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)));
        BodyMove.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
        Hero.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.96, TimeSpan.FromMilliseconds(520)));
        HeroMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(620)) { EasingFunction = ease });
        if (item.RequiresPlan) _ = CheckAccessAsync(fromShop: false);
    }

    /// <summary>Confere se a conta já tem o plano. Na compra, assim que confirmar, volta com o botão BAIXAR.</summary>
    async Task CheckAccessAsync(bool fromShop)
    {
        if (Item is not { RequiresPlan: true } app || Service is null || _checking || app.IsBusy) return;
        _checking = true;
        try
        {
            var access = await Service.CheckAccessAsync(app);
            if (Item != app) return;
            if (access != Access.Unknown || app.Access == Access.Unknown) app.Access = access;
            app.Refresh();
            if (fromShop && _waitingPurchase && access == Access.Allowed)
            {
                CloseShop();
                if (!app.IsInstalled) app.StatusText = "Compra confirmada! Agora é só clicar em BAIXAR.";
            }
        }
        finally { _checking = false; }
    }

    // ---------------- Compra dentro da aba ----------------

    public async void OpenShop()
    {
        if (Item is not { } app || app.BuyPath.Length == 0) return;
        ShopBackText.Text = "Voltar para o " + app.Name;
        _waitingPurchase = app.Access != Access.Allowed;
        ShopHost.Visibility = Visibility.Visible;
        try
        {
            if (!_shopReady)
            {
                var env = WebEnvironment is null ? null : await WebEnvironment();
                ShopWeb.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 6, 3, 11);
                await ShopWeb.EnsureCoreWebView2Async(env);
                var core = ShopWeb.CoreWebView2;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                // Sem zoom (dono, 13 Dez): Ctrl+roda, Ctrl+/Ctrl- e pinça não mudam o tamanho da página.
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.IsPinchZoomEnabled = false;
                ShopWeb.ZoomFactor = 1.0;
                ShopWeb.ZoomFactorChanged += (_, _) => { if (ShopWeb.ZoomFactor != 1.0) ShopWeb.ZoomFactor = 1.0; };
                // Pagamento e login abrem aqui mesmo, sem jogar a pessoa para o navegador.
                core.NewWindowRequested += (_, e) => { e.Handled = true; core.Navigate(e.Uri); };
                core.DownloadStarting += (_, e) =>
                {
                    // Botão de baixar da página: o launcher baixa e instala (só o que a página da compra oferece).
                    if (!Uri.TryCreate(e.DownloadOperation.Uri, UriKind.Absolute, out var u) || !Catalog.IsSite(u)) return;
                    e.Cancel = true;
                    if (Catalog.ByDownloadPath(u.AbsolutePath) is { RequiresCode: false } target && target == Item)
                    {
                        CloseShop();
                        _ = Service?.InstallAsync(target);
                    }
                };
                core.NavigationCompleted += async (_, _) => await CheckAccessAsync(fromShop: true);
                _shopReady = true;
            }
            ShopWeb.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            ShopWeb.CoreWebView2.Navigate(Catalog.SiteBase + app.BuyPath);
            _purchaseWatch.Start();
        }
        catch (Exception ex)
        {
            CloseShop();
            app.ErrorText = "Não deu para abrir a página de compra: " + ex.Message;
        }
    }

    void CloseShop()
    {
        _purchaseWatch.Stop();
        ShopHost.Visibility = Visibility.Collapsed;
        // Leve: a página de compra fechada quase não usa memória até abrir de novo.
        try { if (ShopWeb.CoreWebView2 is { } c) c.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; } catch { }
    }

    void ShopBack_Click(object sender, RoutedEventArgs e)
    {
        CloseShop();
        _ = CheckAccessAsync(fromShop: false);
    }

    // ---------------- Botões ----------------

    /// <summary>O mesmo que o botão principal da página (usado pelos cartões da página inicial).</summary>
    public void PressMain() => Main_Click(this, new RoutedEventArgs());

    async void Main_Click(object sender, RoutedEventArgs e)
    {
        if (Item is not { } app || Service is null) return;
        if (app.State == AppState.Installed) { Service.Open(app); return; }
        if (app.NeedsPurchase) { OpenShop(); return; }
        await Service.InstallAsync(app);
    }

    async void Reinstall_Click(object sender, RoutedEventArgs e)
    {
        if (Item is not { } app || Service is null || app.IsBusy || !app.CanReinstall) return;
        app.State = AppState.NotInstalled;
        if (app.NeedsPurchase) { OpenShop(); return; }
        await Service.InstallAsync(app);
    }

    void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } app) Service?.Cancel(app);
    }

    void Site_Click(object sender, RoutedEventArgs e)
    {
        if (Item is not { } app) return;
        if (app.BuyPath.Length > 0) OpenShop();
        else OpenSiteRequested?.Invoke(app);
    }
}
