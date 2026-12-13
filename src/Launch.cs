using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace BlackHoleLauncher;

/// <summary>
/// Abrir os apps pelo launcher, como o Riot Client: o atalho chama "BlackHole.exe --abrir=&lt;app&gt;",
/// o launcher aparece primeiro e só então abre o app.
/// </summary>
public static class Launch
{
    /// <summary>Onde os apps HIDRA acham o launcher para abrir por ele (HKCU\Software\BLACK HOLE\Launcher).</summary>
    public const string RegistryKey = @"Software\BLACK HOLE\Launcher";

    public static void RegisterLauncherPath()
    {
        var exe = Environment.ProcessPath;
        // Só a cópia instalada se registra (a de teste em bin\ não).
        if (exe is null || exe.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RegistryKey);
            key.SetValue("Path", exe);
            key.SetValue("Version", typeof(Launch).Assembly.GetName().Version?.ToString(3) ?? "");
        }
        catch { }
    }

    /// <summary>
    /// Atalhos no Menu Iniciar (pasta BLACK HOLE) para cada app instalado, apontando para o launcher.
    /// Fixar um deles na barra de tarefas abre o launcher primeiro, depois o app.
    /// </summary>
    public static void SyncShortcuts()
    {
        var exe = Environment.ProcessPath;
        if (exe is null || exe.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase)) return;
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "BLACK HOLE");
        foreach (var app in Catalog.All)
        {
            var lnk = Path.Combine(dir, app.Name + ".lnk");
            try
            {
                if (!app.IsInstalled) { if (File.Exists(lnk)) File.Delete(lnk); continue; }
                if (File.Exists(lnk)) continue;
                Directory.CreateDirectory(dir);
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType is null) return;
                dynamic shell = Activator.CreateInstance(shellType)!;
                dynamic sc = shell.CreateShortcut(lnk);
                sc.TargetPath = exe;
                sc.Arguments = "--abrir=" + app.Id;
                sc.WorkingDirectory = Path.GetDirectoryName(exe);
                sc.IconLocation = app.InstalledExe + ",0";
                sc.Description = app.Name + " pelo launcher BLACK HOLE";
                sc.Save();
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
    }
}
