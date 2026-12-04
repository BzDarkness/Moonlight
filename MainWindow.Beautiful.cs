using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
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

    // ---------- Telas da janela completa "emprestadas" ao Beautiful ----------
    // Skins (e criador), biblioteca de mods (lista, instalados, modpacks), conversas e Golden Moon são as MESMAS telas
    // do modo completo: o Beautiful as encaixa nas suas abas e, ao fechar, devolve cada uma ao lugar de origem.

    private sealed record LentPage(FrameworkElement Page, Panel? Parent, int Index, Thickness Margin);

    private readonly Dictionary<string, LentPage> _lent = new();
    private readonly Dictionary<string, object> _lentOwner = new();

    internal bool BeautyGoldenActive => GoldenActive;

    private static void DetachFromParent(FrameworkElement el)
    {
        switch (el.Parent)
        {
            case Panel p: p.Children.Remove(el); break;
            case Decorator d: d.Child = null; break;
            case ContentControl c: c.Content = null; break;
        }
    }

    internal FrameworkElement? BeautyLendPage(string tag, object owner)
    {
        FrameworkElement? page = tag switch
        {
            "Skins" => PageSkins,
            "Mods" => PageMods,
            "Friends" => PageFriends,
            "Golden" => PageGolden,
            _ => null
        };
        if (page == null) return null;

        if (!_lent.ContainsKey(tag))
        {
            var parent = page.Parent as Panel;
            _lent[tag] = new LentPage(page, parent, parent?.Children.IndexOf(page) ?? -1, page.Margin);
        }

        DetachFromParent(page);   // sai da janela grande (ou da janela Beautiful anterior)
        page.Margin = new Thickness(0);
        page.Visibility = Visibility.Visible;
        _lentOwner[tag] = owner;
        return page;
    }

    /// <summary>A janela Beautiful que fechou devolve à janela grande as telas que ainda são dela.</summary>
    internal void BeautyReleasePages(object owner)
    {
        foreach (var tag in _lentOwner.Where(kv => ReferenceEquals(kv.Value, owner)).Select(kv => kv.Key).ToList())
        {
            _lentOwner.Remove(tag);
            if (!_lent.Remove(tag, out var l)) continue;

            DetachFromParent(l.Page);
            l.Page.Margin = l.Margin;
            l.Page.Visibility = Visibility.Collapsed;
            if (l.Parent != null && !l.Parent.Children.Contains(l.Page))
                l.Parent.Children.Insert(Math.Clamp(l.Index, 0, l.Parent.Children.Count), l.Page);
        }
    }

    /// <summary>Acorda a tela emprestada (as outras dormem para poupar memória) e faz o que a janela completa faria ao abri-la.</summary>
    internal void BeautyActivatePage(string tag)
    {
        _renderPaused = false;   // o boneco 3D só descansa quando a janela some de verdade
        SetActiveTab(tag);

        if (tag == "Mods") EnterModsPage();
        if (tag == "Friends" && _chatWith != null) ClearUnread(_chatWith);
        if (tag == "Skins")
        {
            SkinView.Paused = false;
            SkinEditorView.Paused = false;
        }
    }

    /// <summary>Pega a cor de cada mod pela foto dele (usada nos cartões sem banner do modo Beautiful).</summary>
    internal void BeautyColorize(List<ContentItem> items)
    {
        if (items is { Count: > 0 }) _ = ColorizeAsync(items);
    }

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

    /// <summary>
    /// Refaz a janela Beautiful com o visual novo (cores, fundo, menu, letras…), no mesmo lugar, no mesmo tamanho e na mesma aba.
    /// A janela velha só fecha depois que a nova já apareceu, então não pisca.
    /// </summary>
    internal void BeautyReopen(int tab)
    {
        var old = _beauty;
        if (old == null) return;

        try
        {
            var r = old.WindowState == WindowState.Normal
                ? new Rect(old.Left, old.Top, old.Width, old.Height)
                : old.RestoreBounds;

            var fresh = new BeautifulWindow(this, tab);
            fresh.WindowStartupLocation = WindowStartupLocation.Manual;
            if (!r.IsEmpty && r.Width > 100 && r.Height > 100)
            {
                fresh.Left = r.Left;
                fresh.Top = r.Top;
                fresh.Width = r.Width;
                fresh.Height = r.Height;
            }
            if (old.WindowState == WindowState.Maximized) fresh.WindowState = WindowState.Maximized;

            _beauty = fresh;
            fresh.ContentRendered += (_, _) =>
            {
                old.Switching = true; // fechar a janela velha não fecha o launcher
                try { old.Close(); } catch { /* */ }
            };
            fresh.Show();
            fresh.Activate();
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Modo Beautiful: não consegui aplicar o visual novo", ex);
        }
    }

    // ---------- Extras que a janela bonita lê ----------

    /// <summary>Limite de quadros das animações (0 = padrão). Vale na próxima abertura do launcher.</summary>
    internal int BeautyFpsCap
    {
        get => (_state.FpsCap is 20 or 30) ? _state.FpsCap : 0;
        set { _state.FpsCap = (value is 20 or 30) ? value : 0; SaveState(); }
    }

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
