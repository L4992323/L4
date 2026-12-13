using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BlackHoleLauncher;

/// <summary>Como o arquivo baixado vira app instalado.</summary>
public enum PackageKind
{
    /// <summary>.zip com o HIDRA.exe dentro; instala com "HIDRA.exe --install --quiet" (o mesmo que o Setup faz).</summary>
    ZipWithInstaller,
    /// <summary>Setup do Inno Setup; roda calado com a janelinha de progresso.</summary>
    SetupExe,
    /// <summary>O próprio .exe se instala em Arquivos de Programas ao abrir e fica rodando na bandeja.</summary>
    SelfInstallingExe,
}

public enum AppState { NotInstalled, Installed, Downloading, Installing }

/// <summary>O que a conta logada no launcher pode baixar (mesma regra do site).</summary>
public enum Access { Unknown, NeedsLogin, NoPlan, Allowed }

/// <summary>Um app da sidebar (menos o site) e o estado dele neste PC.</summary>
public sealed class AppItem : INotifyPropertyChanged
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Label { get; init; }
    public required string Kicker { get; init; }
    public required string Tagline { get; init; }
    public required string[] Features { get; init; }
    public required string Note { get; init; }
    public required string Icon { get; init; }
    public required string Hero { get; init; }
    public required Color Accent { get; init; }
    public Color ButtonText { get; init; } = Color.FromRgb(0x0A, 0x06, 0x12);
    /// <summary>Endereços do site que entregam o arquivo (o primeiro é o usado pelo botão).</summary>
    public required string[] DownloadPaths { get; init; }
    public required string PagePath { get; init; }
    public required string FileName { get; init; }
    public required PackageKind Kind { get; init; }
    public required string InstalledExe { get; init; }
    public string SizeHint { get; init; } = "";
    /// <summary>Só baixa com plano ativo: sem plano o botão vira ASSINAR e abre a compra na própria aba.</summary>
    public bool RequiresPlan { get; init; }
    /// <summary>Só baixa com o código do campeonato (por enquanto bloqueado).</summary>
    public bool RequiresCode { get; init; }
    public string BuyPath { get; init; } = "";

    public ImageSource IconSource => Img(Icon);
    public ImageSource HeroSource => Img(Hero);
    public SolidColorBrush AccentBrush => Frozen(Accent);
    public SolidColorBrush ButtonTextBrush => Frozen(ButtonText);
    public Color AccentGlow => Color.FromArgb(0x4A, Accent.R, Accent.G, Accent.B);
    public Color AccentFaint => Color.FromArgb(0x16, Accent.R, Accent.G, Accent.B);

    AppState _state;
    double _progress;
    string _status = "";
    string _error = "";
    string _version = "";
    Access _access;

    public Access Access { get => _access; set { if (Set(ref _access, value)) RaiseAll(); } }

    public AppState State { get => _state; set { if (Set(ref _state, value)) RaiseAll(); } }
    public double Progress { get => _progress; set { if (Set(ref _progress, value)) Raise(nameof(MainButtonText)); } }
    public string StatusText { get => _status; set => Set(ref _status, value); }
    public string ErrorText { get => _error; set { if (Set(ref _error, value)) Raise(nameof(HasError)); } }
    public string InstalledVersion { get => _version; private set { if (Set(ref _version, value)) Raise(nameof(HomeInfo)); } }

    /// <summary>Selo do cartão na página inicial.</summary>
    public string HomeChip => State switch
    {
        AppState.Installed => "● Instalado",
        AppState.Downloading => "Baixando",
        AppState.Installing => "Instalando",
        _ => "Não instalado",
    };
    /// <summary>Linha de versão/tamanho do cartão na página inicial.</summary>
    public string HomeInfo => IsInstalled
        ? (InstalledVersion.Length > 0 ? $"Versão {InstalledVersion}" : "Instalado")
        : SizeHint.Length > 0 ? SizeHint : "Pronto para baixar";

    public bool HasError => ErrorText.Length > 0;
    public bool IsBusy => State is AppState.Downloading or AppState.Installing;
    public bool IsDownloading => State == AppState.Downloading;
    public bool IsInstalled => State == AppState.Installed;
    public bool CanPress => !IsBusy;
    /// <summary>Precisa assinar antes de baixar (botão ASSINAR).</summary>
    public bool NeedsPurchase => RequiresPlan && State == AppState.NotInstalled && Access != Access.Allowed;
    /// <summary>Campo do código do campeonato no lugar do BAIXAR.</summary>
    public bool ShowCodeBox => RequiresCode && State == AppState.NotInstalled;
    public bool ShowMainButton => !ShowCodeBox;
    public bool CanReinstall => IsInstalled && !RequiresCode;
    public string MainButtonText => State switch
    {
        AppState.Installed => "ABRIR",
        AppState.Downloading => Progress > 0 ? $"BAIXANDO  {Progress:0}%" : "CONECTANDO…",
        AppState.Installing => "INSTALANDO…",
        _ when NeedsPurchase => "ASSINAR HIDRA OPTIMIZER",
        _ => "BAIXAR",
    };

    /// <summary>Confere no disco se o app está instalado (não mexe se estiver baixando/instalando).</summary>
    public void Refresh()
    {
        if (IsBusy) return;
        if (File.Exists(InstalledExe) && !Catalog.PretendNotInstalled)
        {
            InstalledVersion = ReadVersion(InstalledExe);
            State = AppState.Installed;
            StatusText = InstalledVersion.Length > 0 ? $"Instalado  ·  versão {InstalledVersion}" : "Instalado";
        }
        else
        {
            InstalledVersion = "";
            State = AppState.NotInstalled;
            StatusText = NeedsPurchase ? "Assine e o download é liberado aqui mesmo."
                : SizeHint.Length > 0 ? $"Não instalado  ·  {SizeHint}" : "Não instalado";
        }
    }

    static string ReadVersion(string exe)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exe);
            var v = info.ProductVersion ?? info.FileVersion ?? "";
            var plus = v.IndexOf('+');
            if (plus >= 0) v = v[..plus];
            return v.Trim();
        }
        catch { return ""; }
    }

    static ImageSource Img(string name)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri($"pack://application:,,,/Assets/{name}");
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
    void RaiseAll()
    {
        foreach (var n in new[] { nameof(IsBusy), nameof(IsDownloading), nameof(IsInstalled), nameof(CanPress), nameof(MainButtonText),
                                 nameof(NeedsPurchase), nameof(ShowCodeBox), nameof(ShowMainButton), nameof(CanReinstall), nameof(HomeChip), nameof(HomeInfo) })
            Raise(n);
    }
}

/// <summary>Os 3 apps baixáveis. O site (item 1) já vem dentro do launcher.</summary>
public static class Catalog
{
    public const string SiteBase = "https://blackholecup.com.br";

    /// <summary>Teste: "--simular-sem-apps" mostra tudo como não instalado.</summary>
    public static readonly bool PretendNotInstalled =
        Environment.GetCommandLineArgs().Any(a => a.Equals("--simular-sem-apps", StringComparison.OrdinalIgnoreCase));

    static string Pf(params string[] parts) =>
        Path.Combine(new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) }.Concat(parts).ToArray());

    public static readonly AppItem Optimizer = new()
    {
        Id = "otimizador",
        Name = "HIDRA OPTIMIZER",
        Label = "OTIMIZADOR",
        Kicker = "OTIMIZADOR  ·  WINDOWS",
        Tagline = "Deixa o Windows pronto para jogar, com diagnóstico honesto do seu PC.",
        Features = new[]
        {
            "Diagnóstico do PC com o que está pesando de verdade",
            "Otimização em etapas, com Desfazer",
            "Modo de Jogo e medição de antes e depois",
        },
        Note = "Assine aqui mesmo no launcher. Assim que a compra for confirmada na sua conta, o botão vira BAIXAR. A instalação pede permissão de administrador.",
        Icon = "opt-icon.png",
        Hero = "opt-hero.png",
        Accent = Color.FromRgb(0x19, 0xF0, 0x8A),
        DownloadPaths = new[] { "/otimizador/baixar/arquivo", "/hermes/baixar/arquivo" },
        PagePath = "/otimizador",
        FileName = "HIDRA-Optimizer.zip",
        Kind = PackageKind.ZipWithInstaller,
        InstalledExe = Pf("HIDRA", "HIDRA.exe"),
        SizeHint = "cerca de 70 MB",
        RequiresPlan = true,
        BuyPath = "/otimizador",
    };

    public static readonly AppItem Core = new()
    {
        Id = "core",
        Name = "HIDRA CORE",
        Label = "CORE",
        Kicker = "TRANSMISSOR DE TELA",
        Tagline = "Transmita sua tela e acesse o PC por código, leve e em 1080p.",
        Features = new[]
        {
            "1080p a 60 quadros usando a placa de vídeo",
            "Salas com a tela e a câmera de todo mundo",
            "Se atualiza sozinho",
        },
        Note = "Download liberado para quem tem o cargo de download no Discord da BLACK HOLE. A instalação pede permissão de administrador.",
        Icon = "core-icon.png",
        Hero = "core-logo.png",
        Accent = Color.FromRgb(0xD9, 0xDE, 0xEA),
        DownloadPaths = new[] { "/hidra-core/baixar" },
        PagePath = "/",
        FileName = "HIDRA-CORE-Setup.exe",
        Kind = PackageKind.SetupExe,
        InstalledExe = Pf("HIDRA CORE", "hidra-core.exe"),
    };

    public static readonly AppItem AntiCheat = new()
    {
        Id = "anticheat",
        Name = "HIDRA ANT CHEATER",
        Label = "ANTI-CHEAT",
        Kicker = "ANTI-CHEAT  ·  CAMPEONATOS",
        Tagline = "O anti-cheat dos campeonatos BLACK HOLE. Liga antes da partida e fica na bandeja.",
        Features = new[]
        {
            "Exigido durante os campeonatos",
            "Não lê a memória do jogo e não usa driver",
            "Se atualiza sozinho",
        },
        Note = "O download do anti-cheat é liberado com o código do campeonato. Ao abrir, ele se instala sozinho e pede permissão de administrador.",
        Icon = "ac-icon.png",
        Hero = "ac-logo.png",
        Accent = Color.FromRgb(0xA0, 0x5C, 0xFF),
        ButtonText = Colors.White,
        DownloadPaths = new[] { "/hidra/arquivo" },
        PagePath = "/hidra",
        FileName = "HidraAC.exe",
        Kind = PackageKind.SelfInstallingExe,
        InstalledExe = Pf("HidraAC", "HidraAC.exe"),
        SizeHint = "cerca de 70 MB",
        RequiresCode = true,
    };

    public static readonly AppItem[] All = { Optimizer, Core, AntiCheat };
    /// <summary>Apps que dependem do plano da conta (mudou a conta, confere de novo).</summary>
    public static IEnumerable<AppItem> Plan => All.Where(a => a.RequiresPlan);

    public static AppItem? ByDownloadPath(string path) =>
        All.FirstOrDefault(a => a.DownloadPaths.Any(p => string.Equals(p, path.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)));

    public static bool IsSite(Uri u) =>
        u.Host.Equals("blackholecup.com.br", StringComparison.OrdinalIgnoreCase) ||
        u.Host.EndsWith(".blackholecup.com.br", StringComparison.OrdinalIgnoreCase);
}
