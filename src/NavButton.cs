using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BlackHoleLauncher;

/// <summary>Botão da sidebar em pé (só o ícone + barrinha da cor do app quando ativo; o nome vai no ToolTip).</summary>
public class NavButton : RadioButton
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(ImageSource), typeof(NavButton));
    public static readonly DependencyProperty AccentProperty =
        DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(NavButton), new PropertyMetadata(Brushes.White));
    public static readonly DependencyProperty GlowProperty =
        DependencyProperty.Register(nameof(Glow), typeof(Color), typeof(NavButton), new PropertyMetadata(Colors.White));
    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(NavButton), new PropertyMetadata(""));
    public static readonly DependencyProperty BadgeProperty =
        DependencyProperty.Register(nameof(Badge), typeof(bool), typeof(NavButton), new PropertyMetadata(false));

    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(NavButton), new PropertyMetadata(""));

    /// <summary>Ícone de fonte (ex.: a casinha) no lugar da imagem.</summary>
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    public ImageSource? Icon { get => (ImageSource?)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Color Glow { get => (Color)GetValue(GlowProperty); set => SetValue(GlowProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    /// <summary>Bolinha verde: app instalado.</summary>
    public bool Badge { get => (bool)GetValue(BadgeProperty); set => SetValue(BadgeProperty, value); }
}
