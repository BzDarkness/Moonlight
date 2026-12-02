using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace MoonlightLauncher;

/// <summary>
/// Janelinha "Logo da abertura": escolher um dos ícones prontos, usar uma imagem do jogador, voltar ao original
/// e ver a abertura rodando. A escolha vale na hora e fica salva para as próximas aberturas.
/// </summary>
internal static class LogoPicker
{
    private static SolidColorBrush Br(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static void Show(Window? owner, MainWindow main)
    {
        var win = new Window
        {
            Title = "Logo da abertura",
            Width = 640,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = Br("#14162C"),
            Foreground = Brushes.White,
            FontFamily = new FontFamily("Segoe UI"),
            UseLayoutRounding = true
        };

        if (owner != null && owner.IsVisible && owner.WindowState != WindowState.Minimized)
        {
            win.Owner = owner;
            win.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else win.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
        root.Children.Add(new TextBlock { Text = "🖼  Logo da abertura", FontSize = 20, FontWeight = FontWeights.Bold });
        root.Children.Add(new TextBlock
        {
            Text = "É o desenho que aparece na tela de carregamento quando o launcher abre. Escolha um ícone pronto ou use uma imagem sua (PNG, JPG, ICO…).",
            FontSize = 12.5,
            Foreground = Br("#B4B9D9"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 16)
        });

        var wrap = new WrapPanel();
        root.Children.Add(wrap);

        var info = new TextBlock
        {
            FontSize = 12.5,
            Foreground = Br("#9FE7B5"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 6, 0, 0)
        };
        root.Children.Add(info);

        var tiles = new List<(Border Tile, string Key)>();

        void Refresh()
        {
            var chosen = main.SplashIconChoice;
            info.Foreground = Br("#9FE7B5");
            foreach (var (tile, key) in tiles)
            {
                var selected = key == chosen;
                tile.BorderBrush = selected ? Br("#8F7BFF") : Br("#2E3158");
                tile.Background = selected ? Br("#2E2A5E") : Br("#20233F");
            }
        }

        Border MakeTile(string key, string label, FrameworkElement visual, Action onClick)
        {
            var stack = new StackPanel();
            stack.Children.Add(visual);
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Br("#CFCBF0"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 7, 0, 0)
            });

            var tile = new Border
            {
                Width = 88,
                Height = 104,
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1.5),
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(6, 10, 6, 6),
                Cursor = Cursors.Hand,
                Child = stack
            };
            tile.MouseLeftButtonUp += (_, _) => onClick();
            return tile;
        }

        Image Pic(string choice)
        {
            var img = new Image { Width = 54, Height = 54, Stretch = Stretch.Uniform, Source = LogoStore.Load(choice, 128) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }

        // Ícones prontos
        foreach (var preset in LogoStore.Presets)
        {
            var key = preset.Key;
            var tile = MakeTile(key, preset.Label, Pic(key), () =>
            {
                main.SetSplashIcon(key);
                info.Text = "✔ Logo trocado. Ele aparece na próxima abertura do launcher.";
                Refresh();
            });
            tiles.Add((tile, key));
            wrap.Children.Add(tile);
        }

        // Imagem do jogador (aparece depois que ele escolhe uma)
        Border? customTile = null;
        void AddCustomTile()
        {
            if (customTile != null || !LogoStore.HasCustom) return;
            customTile = MakeTile(LogoStore.CustomKey, "Meu logo", Pic(LogoStore.CustomKey), () =>
            {
                main.SetSplashIcon(LogoStore.CustomKey);
                info.Text = "✔ Usando o seu logo.";
                Refresh();
            });
            tiles.Add((customTile, LogoStore.CustomKey));
            wrap.Children.Insert(LogoStore.Presets.Length, customTile);
        }
        AddCustomTile();

        var browse = MakeTile("", "Escolher…", new TextBlock
        {
            Text = "📁", FontSize = 34, HorizontalAlignment = HorizontalAlignment.Center, Height = 54
        }, () =>
        {
            var dlg = new OpenFileDialog
            {
                Title = "Escolha a imagem do logo",
                Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico|Todos os arquivos|*.*"
            };
            if (dlg.ShowDialog(win) != true) return;

            if (main.SetSplashCustom(dlg.FileName))
            {
                // Se já havia um "Meu logo", troca o desenho dele pela imagem nova.
                if (customTile != null && customTile.Child is StackPanel sp && sp.Children.Count > 0)
                    sp.Children[0] = Pic(LogoStore.CustomKey);
                AddCustomTile();
                info.Text = "✔ Pronto! Seu logo vai aparecer na abertura.";
                Refresh();
            }
            else
            {
                info.Foreground = Br("#FF9AA2");
                info.Text = "Não consegui abrir essa imagem. Tente um PNG ou JPG.";
            }
        });
        // O "Escolher…" nunca fica marcado.
        browse.BorderBrush = Br("#2E3158");
        browse.Background = Br("#20233F");
        wrap.Children.Add(browse);

        Refresh();

        // Botões
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };

        Button Btn(string text, bool primary, Action click)
        {
            var b = new Button
            {
                Content = text,
                Padding = new Thickness(18, 8, 18, 8),
                Margin = new Thickness(8, 0, 0, 0),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Style = primary ? LiteWindow.AccentButton("10", "0") : LiteWindow.GlassButton()
            };
            b.Click += (_, _) => click();
            return b;
        }

        row.Children.Add(Btn("▶  Ver a abertura", false, () => _ = StartupSplash.PreviewAsync()));
        row.Children.Add(Btn("Fechar", true, win.Close));
        root.Children.Add(row);

        win.Content = root;
        win.Show();
    }
}
