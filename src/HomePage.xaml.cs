using System.Windows;
using System.Windows.Controls;

namespace BlackHoleLauncher;

/// <summary>Início (a casinha): destaque do site e os cartões dos apps.</summary>
public partial class HomePage : UserControl
{
    /// <summary>"Abrir o site".</summary>
    public event Action? OpenSiteRequested;
    /// <summary>Botão de um cartão: vai para a página do app e faz o mesmo que o botão principal de lá.</summary>
    public event Action<AppItem>? AppRequested;

    public HomePage()
    {
        InitializeComponent();
        Apps.ItemsSource = Catalog.All;
        CountText.Text = $"{Catalog.All.Length} aplicativos  ·  BLACK HOLE";
    }

    void Site_Click(object sender, RoutedEventArgs e) => OpenSiteRequested?.Invoke();

    void Card_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AppItem app) AppRequested?.Invoke(app);
    }
}
