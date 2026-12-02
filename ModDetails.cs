using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MoonlightLauncher;

/// <summary>
/// Janela que abre ao clicar em um mod (aba Mods, nas duas interfaces): mostra a descrição completa,
/// versões, loaders, ambiente, licença, datas, galeria de fotos e links. Os dados extras vêm do
/// Modrinth/CurseForge na hora; se a internet falhar, continua mostrando o que já veio na lista.
/// </summary>
internal sealed class ModDetailsWindow : Window
{
    private const string PanelC = "#17142A";
    private const string CardC = "#221E3C";
    private const string MutedC = "#9AA0C8";
    private const string SoftC = "#C9CDE8";

    private readonly ContentItem _item;
    private readonly string _cfKey;
    private readonly Action<string> _openUrl;
    private readonly StackPanel _extra = new();

    public ModDetailsWindow(ContentItem item, string cfKey, Action<string> openUrl, Action<ContentItem> install)
    {
        _item = item;
        _cfKey = cfKey;
        _openUrl = openUrl;

        Title = item.Title;
        Width = 760;
        Height = 700;
        MinWidth = 520;
        MinHeight = 420;
        ShowInTaskbar = false;
        Background = LiteWindow.Rgb(PanelC);
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI");
        UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // ----- Topo: ícone, nome, autor e números -----
        var head = Header();
        root.Children.Add(head);

        // ----- Meio: resumo + informações (carregadas da internet) -----
        var body = new StackPanel { Margin = new Thickness(24, 4, 24, 18) };
        if (!string.IsNullOrWhiteSpace(item.Description))
            body.Children.Add(new TextBlock
            {
                Text = item.Description, FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 20,
                Foreground = LiteWindow.Rgb(SoftC), Margin = new Thickness(0, 4, 0, 14)
            });

        body.Children.Add(BasicInfo());
        _extra.Children.Add(Muted("⏳  Carregando mais informações…"));
        body.Children.Add(_extra);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        // ----- Rodapé: botões -----
        var foot = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(24, 12, 24, 18)
        };
        var close = Btn("Fechar", false);
        close.Click += (_, _) => Close();
        foot.Children.Add(close);

        if (item.PageUrl.StartsWith("http"))
        {
            var site = Btn("🌐  Abrir no site", false);
            site.Margin = new Thickness(10, 0, 0, 0);
            site.Click += (_, _) => _openUrl(item.PageUrl);
            foot.Children.Add(site);
        }

        var act = Btn(item.ActionLabel, true);
        act.Margin = new Thickness(10, 0, 0, 0);
        act.Click += (_, _) =>
        {
            Close();
            if (item.Type == "modpack") _openUrl(item.PageUrl);
            else install(item);
        };
        foot.Children.Add(act);
        Grid.SetRow(foot, 2);
        root.Children.Add(foot);

        Content = root;
        Loaded += async (_, _) => await LoadExtraAsync();
    }

    /// <summary>Diz se o clique veio de dentro de um botão (aí o cartão não deve abrir esta janela).</summary>
    public static bool InsideButton(DependencyObject? d)
    {
        while (d != null)
        {
            if (d is System.Windows.Controls.Primitives.ButtonBase) return true;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return false;
    }

    // ---------- Pedaços da janela ----------

    private static Button Btn(string text, bool primary) => new()
    {
        Content = text, Height = 36, Padding = new Thickness(18, 0, 18, 0), FontSize = 13, FontWeight = FontWeights.SemiBold,
        Style = primary ? LiteWindow.AccentButton("10", "10") : LiteWindow.GlassButton()
    };

    private static TextBlock Muted(string text, double size = 12.5) => new()
    {
        Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Foreground = LiteWindow.Rgb(MutedC)
    };

    private static TextBlock Section(string text) => new()
    {
        Text = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = LiteWindow.Rgb(MutedC),
        Margin = new Thickness(0, 16, 0, 8)
    };

    private UIElement Header()
    {
        var icon = new Border
        {
            Width = 76, Height = 76, CornerRadius = new CornerRadius(16), ClipToBounds = true,
            Background = LiteWindow.Rgb("#2E2950"), Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = "🧩", FontSize = 32, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        if (_item.IconUrl.StartsWith("http"))
        {
            var img = LoadImage(_item.IconUrl, 152);
            if (img != null) icon.Child = new Image { Source = img, Stretch = Stretch.UniformToFill };
        }

        var title = new TextBlock
        {
            Text = _item.Title, FontSize = 24, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap
        };

        var stats = $"por {_item.Author}   ·   ⬇ {_item.DownloadsText}";
        if (_item.HasFollows) stats += $"   ·   ❤ {_item.FollowsText}";
        stats += $"   ·   {_item.Source}";

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(title);
        texts.Children.Add(new TextBlock { Text = stats, FontSize = 12.5, Margin = new Thickness(0, 4, 0, 0), Foreground = LiteWindow.Rgb(MutedC) });

        var cats = _item.Categories.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (cats.Length > 0)
        {
            var chips = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var c in cats.Take(10))
                chips.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(0, 0, 6, 6),
                    Background = LiteWindow.Rgb("#2E2950"),
                    Child = new TextBlock { Text = c, FontSize = 11, Foreground = LiteWindow.Rgb(SoftC) }
                });
            texts.Children.Add(chips);
        }

        var g = new Grid { Margin = new Thickness(24, 22, 24, 14) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(icon);
        Grid.SetColumn(texts, 1);
        g.Children.Add(texts);
        return g;
    }

    // Informações que já vieram na lista (aparecem na hora).
    private UIElement BasicInfo()
    {
        var rows = new List<(string, string)>();
        rows.Add(("Tipo", _item.Type switch
        {
            "modpack" => "Modpack", "resourcepack" => "Textura", "shader" => "Shader", _ => "Mod"
        }));
        if (_item.UpdatedText.Length > 0) rows.Add(("Atualizado", _item.UpdatedText));
        return InfoGrid(rows);
    }

    private static UIElement InfoGrid(List<(string Label, string Value)> rows)
    {
        var card = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 16, 12), Background = LiteWindow.Rgb(CardC) };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < rows.Count; i++)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = new TextBlock { Text = rows[i].Label, FontSize = 12.5, Foreground = LiteWindow.Rgb(MutedC), Margin = new Thickness(0, 3, 0, 3) };
            var v = new TextBlock { Text = rows[i].Value, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) };
            Grid.SetRow(l, i);
            Grid.SetRow(v, i);
            Grid.SetColumn(v, 1);
            g.Children.Add(l);
            g.Children.Add(v);
        }
        card.Child = g;
        return card;
    }

    private static BitmapImage? LoadImage(string url, int decodeWidth)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(url);
            bmp.DecodePixelWidth = decodeWidth;
            bmp.EndInit(); // baixa em segundo plano, sem travar a janela
            return bmp;
        }
        catch { return null; }
    }

    // ---------- Dados completos (internet) ----------

    private async Task LoadExtraAsync()
    {
        try
        {
            var d = await ContentApi.GetDetailsAsync(_item, _cfKey);
            _extra.Children.Clear();

            var rows = new List<(string, string)>();
            if (d.Loaders.Length > 0) rows.Add(("Loaders", d.Loaders));
            if (d.Versions.Length > 0) rows.Add(("Versões", d.Versions));
            if (d.Env.Length > 0) rows.Add(("Ambiente", d.Env));
            if (d.License.Length > 0) rows.Add(("Licença", d.License));
            if (d.Created.Length > 0) rows.Add(("Criado em", d.Created));
            if (d.Updated.Length > 0) rows.Add(("Atualizado em", d.Updated));
            if (rows.Count > 0)
            {
                _extra.Children.Add(Section("📋  INFORMAÇÕES"));
                _extra.Children.Add(InfoGrid(rows));
            }

            if (d.Gallery.Count > 0)
            {
                _extra.Children.Add(Section("🖼  GALERIA"));
                var strip = new StackPanel { Orientation = Orientation.Horizontal };
                foreach (var url in d.Gallery.Take(8))
                {
                    var bmp = LoadImage(url, 440);
                    if (bmp == null) continue;
                    var img = new Image
                    {
                        Source = bmp, Height = 150, Stretch = Stretch.Uniform, Cursor = Cursors.Hand,
                        ToolTip = "Clique para abrir a foto no navegador"
                    };
                    var u = url;
                    img.MouseLeftButtonUp += (_, _) => _openUrl(u);
                    strip.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(10), ClipToBounds = true, Margin = new Thickness(0, 0, 10, 0),
                        Background = LiteWindow.Rgb(CardC), Child = img
                    });
                }
                _extra.Children.Add(new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = strip
                });
            }

            if (d.Body.Length > 0)
            {
                _extra.Children.Add(Section("📝  SOBRE"));
                _extra.Children.Add(new TextBlock
                {
                    Text = d.Body, FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 19,
                    Foreground = LiteWindow.Rgb(SoftC)
                });
            }

            if (d.Links.Count > 0)
            {
                _extra.Children.Add(Section("🔗  LINKS"));
                var wrap = new WrapPanel();
                foreach (var (label, url) in d.Links)
                {
                    var b = Btn(label, false);
                    b.Margin = new Thickness(0, 0, 8, 8);
                    var u = url;
                    b.Click += (_, _) => _openUrl(u);
                    wrap.Children.Add(b);
                }
                _extra.Children.Add(wrap);
            }

            if (_extra.Children.Count == 0)
                _extra.Children.Add(Muted("Não há mais informações para este item. Use “Abrir no site” para ver a página completa."));
        }
        catch (Exception ex)
        {
            LauncherLog.Write($"Detalhes de {_item.Title}", ex);
            _extra.Children.Clear();
            _extra.Children.Add(Muted("Não consegui carregar mais detalhes agora (verifique a internet). " +
                                      "Você ainda pode instalar ou abrir a página no site."));
        }
    }
}
