using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MoonlightLauncher;

/// <summary>
/// Abas do menu de cima agrupadas: em vez de 11 ícones, ficam 7. Cada ícone de "grupo" (Mods, Perfil, Ajustes)
/// abre uma tela com um seletor em pílula no alto, ex.: [ Explorar | Biblioteca ].
/// As telas de dentro são as mesmas de antes, só que encaixadas aqui.
/// </summary>
public sealed partial class BeautifulWindow
{
    private sealed class SubPage
    {
        public string Tag = "";
        public string Label = "";
        public Func<FrameworkElement> Build = null!;
        public Action? OnShow;
        public Action? OnHide;
        public FrameworkElement? Page;
    }

    // Qual parte de cada grupo estava aberta (continua a mesma quando a janela é refeita ao mudar o visual).
    private static readonly Dictionary<string, int> SubMemory = new();

    // tag da tela de dentro -> (tag do grupo, posição no seletor). Usado por NavigateTag.
    private readonly Dictionary<string, (string Group, int Index)> _subHome = new();

    private NavItem MakeGroup(string tag, string title, string glyph, string tip, params SubPage[] subs)
    {
        for (var k = 0; k < subs.Length; k++) _subHome[subs[k].Tag] = (tag, k);

        Grid? content = null;
        Seg? seg = null;
        var cur = -1;

        void Show(int k, bool invokeShow)
        {
            if (content == null || k < 0 || k >= subs.Length || k == cur) return;
            if (cur >= 0) subs[cur].OnHide?.Invoke();
            cur = k;
            SubMemory[tag] = k;

            var sp = subs[k];
            sp.Page ??= sp.Build();
            content.Children.Clear();
            content.Children.Add(sp.Page);
            if (invokeShow) sp.OnShow?.Invoke();
        }

        var item = new NavItem { Tag = tag, Title = title, Glyph = glyph, Tip = tip };

        item.Build = () =>
        {
            var start = SubMemory.TryGetValue(tag, out var m) && m >= 0 && m < subs.Length ? m : 0;

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            seg = Segmented(Array.ConvertAll(subs, s => s.Label), start, 140, k => Show(k, true));
            seg.Root.Margin = new Thickness(0, 0, 0, 12);
            root.Children.Add(seg.Root);

            content = new Grid();
            Grid.SetRow(content, 1);
            root.Children.Add(content);

            Show(start, false);   // o OnShow vem logo depois, quando a aba aparece
            return root;
        };

        item.OnShow = () => { if (cur >= 0) subs[cur].OnShow?.Invoke(); };
        item.OnHide = () => { if (cur >= 0) subs[cur].OnHide?.Invoke(); };

        item.SelectSub = (k, invokeShow) =>
        {
            if (k < 0 || k >= subs.Length) return;
            if (content == null) { SubMemory[tag] = k; return; }   // ainda não foi aberta: abre já na parte certa
            seg?.Select(k);
            Show(k, invokeShow);
        };

        return item;
    }

    // Depois de aplicar um visual novo a janela é refeita; a aba Visual volta para o mesmo ponto da rolagem.
    private void RestoreVisualScroll()
    {
        if (_visualOffset <= 1 || _visualScroll == null) return;
        var off = _visualOffset;
        _visualOffset = 0;
        var sv = _visualScroll;
        Dispatcher.BeginInvoke(() => sv.ScrollToVerticalOffset(off), DispatcherPriority.Loaded);
    }
}
