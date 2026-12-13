using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;

namespace BlackHoleLauncher;

/// <summary>Erro com texto pronto para o jogador ler.</summary>
public sealed class LauncherError(string message) : Exception(message);

/// <summary>
/// Baixa e instala os apps. O download usa os cookies do site aberto no launcher (login do Discord),
/// então valem as mesmas regras do site: plano ativo no otimizador, cargo de download no CORE e no Anti-Cheat.
/// </summary>
public sealed class AppService(Func<Task<(string Cookie, string UserAgent)>> auth)
{
    /// <summary>O site precisa ser mostrado (login, página de planos, página de erro).</summary>
    public event Action<AppItem, Uri>? NeedsSite;

    static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(20),
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BlackHoleLauncher");
    static string DownloadDir => Path.Combine(DataDir, "Downloads");

    readonly Dictionary<string, CancellationTokenSource> _running = new();

    public void Cancel(AppItem app)
    {
        if (_running.TryGetValue(app.Id, out var cts) && app.State == AppState.Downloading) cts.Cancel();
    }

    public void Open(AppItem app)
    {
        app.ErrorText = "";
        Launch.WriteOpenTicket(app);
        try
        {
            Process.Start(new ProcessStartInfo(app.InstalledExe)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(app.InstalledExe)!,
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            app.ErrorText = "O Windows pediu permissão de administrador e ela foi recusada.";
        }
        catch (Exception ex)
        {
            app.ErrorText = "Não deu para abrir: " + ex.Message;
            app.Refresh();
        }
    }

    /// <summary>
    /// Pergunta ao site, sem baixar nada (HEAD), se esta conta pode baixar o app agora.
    /// Mesma regra do download: sem login vai para /entrar, sem plano volta para a página de venda.
    /// </summary>
    public async Task<Access> CheckAccessAsync(AppItem app)
    {
        try
        {
            var (cookie, ua) = await auth();
            if (cookie.Length == 0) return Access.NeedsLogin;
            var url = new Uri(Catalog.SiteBase + app.DownloadPaths[0]);
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            req.Headers.TryAddWithoutValidation("Cookie", cookie);
            if (ua.Length > 0) req.Headers.TryAddWithoutValidation("User-Agent", ua);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            var code = (int)resp.StatusCode;
            if (code is >= 200 and < 300) return Access.Allowed;
            if (code is >= 300 and < 400 && resp.Headers.Location is { } loc)
            {
                var target = loc.IsAbsoluteUri ? loc : new Uri(url, loc);
                return target.AbsolutePath.StartsWith("/entrar", StringComparison.OrdinalIgnoreCase) ? Access.NeedsLogin : Access.NoPlan;
            }
            return Access.Unknown;
        }
        catch { return Access.Unknown; }
    }

    public async Task InstallAsync(AppItem app)
    {
        if (app.IsBusy) return;
        if (app.RequiresCode) return; // anti-cheat: só com o código do campeonato (bloqueado por enquanto)
        using var cts = new CancellationTokenSource();
        _running[app.Id] = cts;
        var ct = cts.Token;
        app.ErrorText = "";
        app.Progress = 0;
        app.State = AppState.Downloading;
        app.StatusText = "Conectando ao site…";
        string? file = null;
        try
        {
            file = await DownloadAsync(app, ct);
            if (file is null) return; // foi para o site (login/planos)

            app.Progress = 100;
            app.State = AppState.Installing;
            app.StatusText = "Instalando… confirme o pedido de administrador do Windows.";
            await RunInstallerAsync(app, file);

            app.State = AppState.NotInstalled; // libera o Refresh
            app.Refresh();
            if (app.State != AppState.Installed)
                app.ErrorText = "A instalação não terminou. Clique em BAIXAR para tentar de novo.";
            else
                app.StatusText = $"Pronto! {app.StatusText}";
        }
        catch (OperationCanceledException)
        {
            app.State = AppState.NotInstalled;
            app.Refresh();
            app.StatusText = "Download cancelado.";
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Fail(app, "Você recusou a permissão de administrador. Sem ela o Windows não deixa instalar.");
        }
        catch (HttpRequestException)
        {
            Fail(app, "Sem conexão com o site da BLACK HOLE. Confira sua internet e tente de novo.");
        }
        catch (IOException) when (!ct.IsCancellationRequested)
        {
            Fail(app, "O download parou no meio (conexão caiu ou disco cheio). Tente de novo.");
        }
        catch (LauncherError ex)
        {
            Fail(app, ex.Message);
        }
        catch (Exception ex)
        {
            Fail(app, "Algo deu errado: " + ex.Message);
        }
        finally
        {
            _running.Remove(app.Id);
            TryDelete(file);
            TryDelete(file is null ? null : file + ".part");
        }
    }

    static void Fail(AppItem app, string message)
    {
        app.State = AppState.NotInstalled;
        app.Refresh();
        app.ErrorText = message;
    }

    /// <summary>Baixa o instalador. Devolve null quando o caso é resolvido no site (login, sem plano, página).</summary>
    async Task<string?> DownloadAsync(AppItem app, CancellationToken ct)
    {
        var (cookie, ua) = await auth();
        var url = new Uri(Catalog.SiteBase + app.DownloadPaths[0]);
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (cookie.Length > 0) req.Headers.TryAddWithoutValidation("Cookie", cookie);
        if (ua.Length > 0) req.Headers.TryAddWithoutValidation("User-Agent", ua);
        req.Headers.TryAddWithoutValidation("Accept", "application/octet-stream,*/*");

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        var code = (int)resp.StatusCode;

        if (code is >= 300 and < 400 && resp.Headers.Location is { } loc)
        {
            var target = loc.IsAbsoluteUri ? loc : new Uri(url, loc);
            app.State = AppState.NotInstalled;
            app.Refresh();
            if (target.AbsolutePath.StartsWith("/entrar", StringComparison.OrdinalIgnoreCase))
            {
                // Depois do login volta para o início do site: nada baixa sozinho, a pessoa escolhe o que baixar.
                target = new Uri(Catalog.SiteBase + target.AbsolutePath + "?next=%2F");
                app.StatusText = "Entre com seu Discord no site e depois clique em BAIXAR aqui.";
            }
            NeedsSite?.Invoke(app, target);
            return null;
        }

        if (!resp.IsSuccessStatusCode)
        {
            throw new LauncherError(code switch
            {
                403 => app == Catalog.Optimizer
                    ? "Sua conta não tem acesso a este download."
                    : $"Sua conta não tem acesso ao {app.Name}. O download é liberado pelo cargo no Discord da BLACK HOLE.",
                429 => "Muitos downloads seguidos. Espere um minuto e tente de novo.",
                503 => "O instalador não está disponível agora. Tente de novo em alguns minutos.",
                _ => $"O site respondeu com erro {code}. Tente de novo.",
            });
        }

        var media = resp.Content.Headers.ContentType?.MediaType ?? "";
        if (media.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
        {
            app.State = AppState.NotInstalled;
            app.Refresh();
            NeedsSite?.Invoke(app, url);
            return null;
        }

        Directory.CreateDirectory(DownloadDir);
        var file = Path.Combine(DownloadDir, app.FileName);
        var part = file + ".part";
        var total = resp.Content.Headers.ContentLength ?? 0;
        long got = 0;
        var clock = Stopwatch.StartNew();
        long lastUi = -1000;

        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
        {
            var buf = new byte[1 << 17];
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                got += n;
                if (clock.ElapsedMilliseconds - lastUi >= 120)
                {
                    lastUi = clock.ElapsedMilliseconds;
                    UpdateProgress(app, got, total, clock.Elapsed.TotalSeconds);
                }
            }
        }
        if (total > 0 && got != total) throw new LauncherError("O download veio incompleto. Tente de novo.");
        UpdateProgress(app, got, total, clock.Elapsed.TotalSeconds);
        File.Move(part, file, overwrite: true);
        return file;
    }

    static void UpdateProgress(AppItem app, long got, long total, double secs)
    {
        var speed = secs > 0.3 ? got / secs : 0;
        var mb = got / 1048576.0;
        if (total > 0)
        {
            app.Progress = Math.Min(100, got * 100.0 / total);
            var left = speed > 0 ? (total - got) / speed : 0;
            app.StatusText = $"{mb:0.0} de {total / 1048576.0:0.0} MB  ·  {speed / 1048576.0:0.0} MB/s" +
                             (left >= 1 ? $"  ·  falta {Eta(left)}" : "");
        }
        else
        {
            app.StatusText = $"{mb:0.0} MB baixados  ·  {speed / 1048576.0:0.0} MB/s";
        }
    }

    static string Eta(double s) => s >= 60 ? $"{(int)(s / 60)} min {(int)(s % 60):00} s" : $"{(int)s} s";

    static async Task RunInstallerAsync(AppItem app, string file)
    {
        var started = DateTime.Now;
        string exe;
        string args;
        switch (app.Kind)
        {
            case PackageKind.ZipWithInstaller:
                var dir = Path.Combine(DownloadDir, app.Id + "-pacote");
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
                await Task.Run(() => ZipFile.ExtractToDirectory(file, dir));
                exe = Directory.EnumerateFiles(dir, Path.GetFileName(app.InstalledExe), SearchOption.AllDirectories).FirstOrDefault()
                      ?? throw new LauncherError("O pacote baixado não tem o instalador. Avise a organização.");
                args = "--install --quiet";
                break;
            case PackageKind.SetupExe:
                exe = file;
                args = "/SILENT /SUPPRESSMSGBOXES /NORESTART";
                break;
            default:
                exe = file;
                args = "";
                break;
        }

        using var proc = Process.Start(new ProcessStartInfo(exe, args)
        {
            UseShellExecute = true, // deixa o Windows mostrar o pedido de administrador
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        }) ?? throw new LauncherError("O instalador não abriu.");

        var limit = TimeSpan.FromMinutes(15);
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < limit)
        {
            if (proc.HasExited) break;
            // O Anti-Cheat se instala e continua aberto na bandeja: pronto quando o .exe instalado aparece.
            if (app.Kind == PackageKind.SelfInstallingExe && File.Exists(app.InstalledExe) &&
                File.GetLastWriteTime(app.InstalledExe) >= started.AddMinutes(-1))
            {
                await Task.Delay(1500);
                break;
            }
            await Task.Delay(700);
        }

        if (proc.HasExited && proc.ExitCode != 0 && !File.Exists(app.InstalledExe))
            throw new LauncherError($"O instalador fechou com erro (código {proc.ExitCode}). Tente de novo.");

        if (app.Kind == PackageKind.ZipWithInstaller)
            TryDeleteDir(Path.Combine(DownloadDir, app.Id + "-pacote"));
    }

    static void TryDelete(string? path)
    {
        if (path is null) return;
        try { if (File.Exists(path)) File.Delete(path); } catch { /* o instalador ainda pode estar usando; fica para a próxima */ }
    }

    static void TryDeleteDir(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    }
}
