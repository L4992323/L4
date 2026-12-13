using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace BlackHoleLauncher;

public partial class AppPage : UserControl
{
    public AppService? Service { get; set; }
    public event Action<AppItem>? OpenSiteRequested;

    public AppPage() => InitializeComponent();

    AppItem? Item => DataContext as AppItem;

    /// <summary>Troca de app com uma entrada suave (texto sobe, arte desliza).</summary>
    public void Show(AppItem item)
    {
        DataContext = item;
        item.Refresh();
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)));
        BodyMove.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
        Hero.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.96, TimeSpan.FromMilliseconds(520)));
        HeroMove.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new DoubleAnimation(40, 0, TimeSpan.FromMilliseconds(620)) { EasingFunction = ease });
    }

    async void Main_Click(object sender, RoutedEventArgs e)
    {
        if (Item is not { } app || Service is null) return;
        if (app.State == AppState.Installed) { Service.Open(app); return; }
        await Service.InstallAsync(app);
    }

    async void Reinstall_Click(object sender, RoutedEventArgs e)
    {
        if (Item is not { } app || Service is null || app.IsBusy) return;
        app.State = AppState.NotInstalled;
        await Service.InstallAsync(app);
    }

    void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } app) Service?.Cancel(app);
    }

    void Site_Click(object sender, RoutedEventArgs e)
    {
        if (Item is { } app) OpenSiteRequested?.Invoke(app);
    }
}
