using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace BlackHoleLauncher;

/// <summary>
/// Minimizar e fechar no canto de cima à direita, flutuando por cima do site e das páginas.
/// É uma janelinha própria, presa à janela principal: o site (WebView2) sempre ficaria por cima
/// de um botão desenhado na própria janela, e assim não precisa de uma faixa vazia no topo.
/// </summary>
public sealed class CaptionOverlay : Window
{
    readonly Window _owner;

    public CaptionOverlay(Window owner, RoutedEventHandler minimize, RoutedEventHandler close)
    {
        _owner = owner;
        Owner = owner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Focusable = false;
        Title = "BLACK HOLE";

        var min = new Button { Content = "", ToolTip = "Minimizar", Style = (Style)owner.FindResource("TopChromeButton") };
        min.Click += minimize;
        var x = new Button { Content = "", ToolTip = "Fechar", Style = (Style)owner.FindResource("TopCloseButton") };
        x.Click += close;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(min);
        row.Children.Add(x);
        Content = new Border
        {
            // Fundo quase opaco: os botões ficam legíveis em cima de qualquer parte do site.
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x07, 0x04, 0x0D)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x1E, 0x15, 0x2D)),
            BorderThickness = new Thickness(1, 0, 0, 1),
            CornerRadius = new CornerRadius(0, 0, 0, 9),
            ClipToBounds = true,
            Child = row,
        };

        owner.LocationChanged += (_, _) => Place();
        owner.SizeChanged += (_, _) => Place();
        owner.StateChanged += (_, _) => Place();
        SizeChanged += (_, _) => Place();
        SourceInitialized += (_, _) =>
        {
            // Clicar no — ou no X não tira o foco da janela principal (assim o clique no ícone da barra de tarefas minimiza).
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, -20 /* GWL_EXSTYLE */, GetWindowLong(h, -20) | 0x08000000 /* WS_EX_NOACTIVATE */);
            Place();
        };
    }

    void Place()
    {
        var me = new WindowInteropHelper(this).Handle;
        var main = new WindowInteropHelper(_owner).Handle;
        if (me == IntPtr.Zero || main == IntPtr.Zero || !GetWindowRect(main, out var r)) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        SetWindowPos(me, IntPtr.Zero, r.Right - w, r.Top, 0, 0, 0x0001 | 0x0004 | 0x0010 /* sem tamanho, sem ordem, sem foco */);
    }

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
}
