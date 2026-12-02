using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace MoonlightLauncher;

// Modo BEAUTIFUL (ver BeautifulWindow.cs): uma interface nova, bonita e cheia de detalhes, com animações ao trocar de aba
// e a aba Mods com legendas traduzíveis para português. Funciona como o modo Leve: a MainWindow continua existindo
// (escondida) porque é ela que guarda contas, versões e sabe instalar e abrir o jogo; a janela bonita só pede essas coisas.
// Tudo que o modo Leve já expõe (LiteAccounts, LiteVersions, LitePlay…) é reaproveitado.
public partial class MainWindow
{
    private BeautifulWindow? _beauty;
    private bool _startBeauty; // o launcher abriu com o modo Beautiful já escolhido

    private void EnterBeautyMode()
    {
        if (_beauty != null) return;

        try
        {
            _beauty = new BeautifulWindow(this);
            _beauty.Show();
            _beauty.Activate();
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Modo Beautiful falhou ao abrir (volta para a interface completa)", ex);
            try { _beauty?.Close(); } catch { /* */ }
            _beauty = null;
            ShowFullWindow();
            return;
        }

        Hide(); // a janela grande some (ela fica só trabalhando por trás)
        Dispatcher.BeginInvoke(() => Perf.TrimMemory(), DispatcherPriority.ApplicationIdle);
    }

    private void ExitBeautyMode(bool showFull = true)
    {
        var b = _beauty;
        if (b == null) return;

        _beauty = null;
        b.Switching = true; // fechar a janela bonita agora não fecha o launcher
        try { b.Close(); } catch { /* */ }
        if (showFull) ShowFullWindow();
    }

    // ---------- Extras que a janela bonita lê ----------

    internal static string BeautyLoaderDesc(Loader l) => Info[l].Desc;

    internal bool BeautyPt
    {
        get => _state.BeautyPt;
        set { _state.BeautyPt = value; SaveState(); }
    }

    internal bool BeautyFx
    {
        get => _state.BeautyFx;
        set { _state.BeautyFx = value; SaveState(); }
    }

    internal string BeautyCurseKey => CfKey;

    internal int BeautyInstalledCount => InstalledVersionConverter.Installed.Count;

    internal int BeautyModsCount()
    {
        try
        {
            var dir = IOPath.Combine(_root, "mods");
            return System.IO.Directory.Exists(dir)
                ? System.IO.Directory.EnumerateFiles(dir, "*.jar").Count()
                : 0;
        }
        catch { return 0; }
    }

    internal void BeautyOpenUrl(string url)
    {
        if (url.StartsWith("http")) OpenUrl(url);
    }

    internal void BeautyFreeMemory() => Perf.TrimMemory();

    /// <summary>Versão do Minecraft (ex.: 1.20.1) tirada da versão escolhida na aba Jogar.</summary>
    internal string BeautyMcVersion()
    {
        var sel = VersionList.SelectedItem as string ?? "";
        var m = Regex.Match(sel, @"^\d+\.\d+(\.\d+)?");
        return m.Success ? m.Value : "";
    }

    /// <summary>Loader do CurseForge/Modrinth que combina com o modo escolhido na aba Jogar.</summary>
    internal string BeautyModsLoader() => _loader switch
    {
        Loader.Forge or Loader.ForgeOptiFine => "forge",
        Loader.NeoForge => "neoforge",
        _ => "fabric"
    };

    /// <summary>Instala um mod/textura/shader pela janela bonita (mesmo caminho da aba Mods). Devolve a mensagem para mostrar.</summary>
    internal async Task<string> BeautyInstallAsync(ContentItem item, string mc, string loader)
    {
        if (item.Type == "modpack")
        {
            BeautyOpenUrl(item.PageUrl);
            return "Abrindo a página do modpack…";
        }

        if (item.Type == "mod" && mc.Length == 0)
            return "Digite a versão do Minecraft (ex.: 1.20.1) para eu instalar o mod certo.";

        try
        {
            var dest = IOPath.Combine(_root, FolderFor(item.Type));
            var report = new List<string>();
            await InstallContentAsync(item.Source, item.Id, item.Type, mc, loader, dest,
                new HashSet<string>(), 0, report);

            if (item.Type == "mod") _ = RefreshInstalledModsAsync();
            return report.Count == 0
                ? $"{item.Title}: nada novo para instalar."
                : "✔ Instalado: " + string.Join(", ", report);
        }
        catch (DownloadBlockedException)
        {
            BeautyOpenUrl(item.PageUrl);
            return $"O autor de “{item.Title}” bloqueou o download fora do site. Abrindo a página…";
        }
        catch (Exception ex)
        {
            LauncherLog.Write($"Erro ao instalar {item.Title} (modo Beautiful)", ex);
            return "Erro ao instalar: " + ex.Message;
        }
    }
}
