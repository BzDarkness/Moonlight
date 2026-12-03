using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MoonlightLauncher;

/// <summary>
/// Seletor de cores do modo Beautiful: quadrado de cor (saturação x brilho), barra do arco-íris, campo #RRGGBB,
/// conta-gotas (pega a cor de qualquer ponto da tela) e as últimas cores usadas.
/// Uso: <c>var hex = BeautyColorPicker.Pick(janela, "#F0609E");</c> (devolve null se a pessoa cancelar).
/// </summary>
internal static class BeautyColorPicker
{
    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint p);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr hdc, int x, int y);

    private static SolidColorBrush Br(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    // ---------- Conversões ----------

    private static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        double r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private static void ToHsv(Color c, out double h, out double s, out double v)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        v = max;
        s = max <= 0 ? 0 : d / max;
        if (d <= 0) h = 0;
        else if (max == r) h = 60 * (((g - b) / d) % 6);
        else if (max == g) h = 60 * ((b - r) / d + 2);
        else h = 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static bool TryParse(string? text, out Color color)
    {
        color = Colors.Black;
        if (!BeautyTheme.TryHex(text, out var hex)) return false;
        color = (Color)ColorConverter.ConvertFromString(hex);
        return true;
    }

    // ---------- Janela ----------

    public static string? Pick(Window owner, string startHex)
    {
        if (!TryParse(startHex, out var start)) start = Colors.White;
        ToHsv(start, out var hue, out var sat, out var val);

        string? result = null;
        var updating = false;

        var win = new Window
        {
            Title = "Escolher cor",
            Width = 340,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Br("#16182E"),
            Foreground = Brushes.White,
            FontFamily = owner.FontFamily,
            UseLayoutRounding = true
        };

        var frame = new Border
        {
            BorderBrush = Br("#44FFFFFF"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(18, 16, 18, 16),
            Background = Br("#16182E")
        };
        var root = new StackPanel();
        frame.Child = root;
        win.Content = frame;
        win.MouseLeftButtonDown += (_, e) =>
        {
            // arrastar pela moldura (fora dos controles)
            if (e.OriginalSource is Border or StackPanel or Grid)
            {
                try { win.DragMove(); } catch { /* soltou rápido */ }
            }
        };

        root.Children.Add(new TextBlock
        {
            Text = "🎨  Escolher cor",
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 12)
        });

        // ---- Quadrado de cor ----
        const double SvW = 302, SvH = 168;
        var svBase = new Rectangle { Width = SvW, Height = SvH, Fill = new SolidColorBrush(FromHsv(hue, 1, 1)) };
        var white = new Rectangle
        {
            Width = SvW,
            Height = SvH,
            Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0)
        };
        var black = new Rectangle
        {
            Width = SvW,
            Height = SvH,
            Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90)
        };
        var thumb = new Ellipse
        {
            Width = 16,
            Height = 16,
            Stroke = Brushes.White,
            StrokeThickness = 2.5,
            Fill = Brushes.Transparent,
            IsHitTestVisible = false
        };
        var thumbRing = new Ellipse
        {
            Width = 20,
            Height = 20,
            Stroke = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)),
            StrokeThickness = 1,
            IsHitTestVisible = false
        };
        var svCanvas = new Canvas { Width = SvW, Height = SvH, Background = Brushes.Transparent, Cursor = Cursors.Cross };
        svCanvas.Children.Add(thumbRing);
        svCanvas.Children.Add(thumb);

        var svGrid = new Grid { Width = SvW, Height = SvH };
        svGrid.Children.Add(svBase);
        svGrid.Children.Add(white);
        svGrid.Children.Add(black);
        svGrid.Children.Add(svCanvas);
        var svHolder = new Border
        {
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            Child = svGrid,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        svHolder.Clip = new RectangleGeometry(new Rect(0, 0, SvW, SvH), 10, 10);
        root.Children.Add(svHolder);

        // ---- Barra do arco-íris ----
        const double HueW = 302;
        var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        for (var i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(FromHsv(i * 60, 1, 1), i / 6.0));
        var hueTrack = new Border
        {
            Width = HueW,
            Height = 12,
            CornerRadius = new CornerRadius(6),
            Background = rainbow,
            VerticalAlignment = VerticalAlignment.Center
        };
        var hueThumb = new Border
        {
            Width = 12,
            Height = 22,
            CornerRadius = new CornerRadius(6),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
        var hueTf = new TranslateTransform();
        hueThumb.RenderTransform = hueTf;
        var hueGrid = new Grid { Width = HueW, Height = 26, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        hueGrid.Children.Add(hueTrack);
        hueGrid.Children.Add(hueThumb);
        root.Children.Add(hueGrid);

        // ---- Hex + conta-gotas + prévia ----
        var hexBox = new TextBox
        {
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderThickness = new Thickness(0),
            FontSize = 15,
            MaxLength = 7,
            VerticalContentAlignment = VerticalAlignment.Center,
            Padding = new Thickness(2, 0, 0, 0),
            Height = 40
        };
        var hexRow = new Grid();
        hexRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hexRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var hash = new TextBlock
        {
            Text = "#",
            Foreground = Br("#9AA0C8"),
            FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 2, 0)
        };
        hexRow.Children.Add(hash);
        Grid.SetColumn(hexBox, 1);
        hexRow.Children.Add(hexBox);
        var hexBorder = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = Br("#22FFFFFF"),
            BorderBrush = Br("#33FFFFFF"),
            BorderThickness = new Thickness(1),
            Child = hexRow
        };

        var preview = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(10),
            BorderBrush = Br("#88FFFFFF"),
            BorderThickness = new Thickness(1.5),
            Margin = new Thickness(0, 0, 10, 0)
        };
        var drop = new Button
        {
            Width = 40,
            Height = 40,
            Margin = new Thickness(10, 0, 0, 0),
            Cursor = Cursors.Hand,
            ToolTip = "Conta-gotas: clique em qualquer ponto da tela para pegar a cor",
            Content = new TextBlock
            {
                Text = "\uEF3C",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 18,
                Foreground = Brushes.White
            },
            Style = BeautyTheme.GlassButton("10")
        };

        var line = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(preview);
        Grid.SetColumn(hexBorder, 1);
        line.Children.Add(hexBorder);
        Grid.SetColumn(drop, 2);
        line.Children.Add(drop);
        root.Children.Add(line);

        // ---- Atualizar tudo a partir de h, s, v ----
        void Redraw(bool fromHex)
        {
            updating = true;
            var c = FromHsv(hue, sat, val);
            svBase.Fill = new SolidColorBrush(FromHsv(hue, 1, 1));
            Canvas.SetLeft(thumb, sat * SvW - 8);
            Canvas.SetTop(thumb, (1 - val) * SvH - 8);
            Canvas.SetLeft(thumbRing, sat * SvW - 10);
            Canvas.SetTop(thumbRing, (1 - val) * SvH - 10);
            hueTf.X = hue / 360.0 * (HueW - 12);
            preview.Background = new SolidColorBrush(c);
            if (!fromHex) hexBox.Text = Hex(c).TrimStart('#');
            updating = false;
        }

        void SetFromSv(Point p)
        {
            sat = Math.Clamp(p.X / SvW, 0, 1);
            val = 1 - Math.Clamp(p.Y / SvH, 0, 1);
            Redraw(false);
        }

        void SetFromHue(Point p)
        {
            hue = Math.Clamp((p.X - 6) / (HueW - 12), 0, 1) * 360;
            if (hue >= 359.9) hue = 359.9;
            Redraw(false);
        }

        svCanvas.MouseLeftButtonDown += (_, e) =>
        {
            svCanvas.CaptureMouse();
            SetFromSv(e.GetPosition(svCanvas));
        };
        svCanvas.MouseMove += (_, e) =>
        {
            if (svCanvas.IsMouseCaptured) SetFromSv(e.GetPosition(svCanvas));
        };
        svCanvas.MouseLeftButtonUp += (_, _) => svCanvas.ReleaseMouseCapture();

        hueGrid.MouseLeftButtonDown += (_, e) =>
        {
            hueGrid.CaptureMouse();
            SetFromHue(e.GetPosition(hueGrid));
        };
        hueGrid.MouseMove += (_, e) =>
        {
            if (hueGrid.IsMouseCaptured) SetFromHue(e.GetPosition(hueGrid));
        };
        hueGrid.MouseLeftButtonUp += (_, _) => hueGrid.ReleaseMouseCapture();

        hexBox.TextChanged += (_, _) =>
        {
            if (updating) return;
            if (TryParse(hexBox.Text, out var c))
            {
                ToHsv(c, out var h, out var s, out var v);
                if (s > 0.001 && v > 0.001) hue = h;   // cinza/preto não mexem no matiz
                sat = s;
                val = v;
                Redraw(true);
            }
        };

        drop.Click += (_, _) =>
        {
            var picked = Eyedrop(win);
            if (picked is Color pc)
            {
                ToHsv(pc, out var h, out var s, out var v);
                if (s > 0.001 && v > 0.001) hue = h;
                sat = s;
                val = v;
                Redraw(false);
            }
        };

        // ---- Últimas cores ----
        var recents = new List<string>(BeautyTheme.Look.RecentColors);
        foreach (var fill in new[] { BeautyTheme.Look.Accent1, BeautyTheme.Look.Accent2, BeautyTheme.Look.Bg1, "#6D3FD0", "#2DD4BF" })
            if (recents.Count < 5 && !recents.Contains(fill, StringComparer.OrdinalIgnoreCase)) recents.Add(fill);

        var recentRow = new UniformGrid { Rows = 1, Columns = 5, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var hex in recents.Take(5))
        {
            var h2 = hex;
            var sw = new Border
            {
                Height = 38,
                Margin = new Thickness(0, 0, 8, 0),
                CornerRadius = new CornerRadius(9),
                Background = Br(h2),
                BorderBrush = Br("#55FFFFFF"),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                ToolTip = h2
            };
            sw.MouseLeftButtonUp += (_, _) =>
            {
                if (!TryParse(h2, out var c)) return;
                ToHsv(c, out var h, out var s, out var v);
                if (s > 0.001 && v > 0.001) hue = h;
                sat = s;
                val = v;
                Redraw(false);
            };
            recentRow.Children.Add(sw);
        }
        root.Children.Add(new TextBlock
        {
            Text = "ÚLTIMAS CORES",
            FontSize = 10.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = Br("#9AA0C8"),
            Margin = new Thickness(2, 16, 0, 0)
        });
        recentRow.Margin = new Thickness(0, 8, -8, 0);
        root.Children.Add(recentRow);

        // ---- Botões ----
        var ok = new Button
        {
            Content = "Aplicar",
            Height = 40,
            Padding = new Thickness(22, 0, 22, 0),
            FontWeight = FontWeights.SemiBold,
            Style = BeautyTheme.AccentButton("11", "14"),
            IsDefault = true
        };
        var cancel = new Button
        {
            Content = "Cancelar",
            Height = 40,
            Padding = new Thickness(18, 0, 18, 0),
            Margin = new Thickness(0, 0, 10, 0),
            Style = BeautyTheme.GlassButton("11"),
            IsCancel = true
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        root.Children.Add(buttons);

        ok.Click += (_, _) =>
        {
            result = Hex(FromHsv(hue, sat, val));
            win.DialogResult = true;
        };
        cancel.Click += (_, _) => win.DialogResult = false;

        Redraw(false);
        win.ShowDialog();
        return result;
    }

    // ---------- Conta-gotas ----------

    /// <summary>Cobre todas as telas com um véu quase invisível; o clique devolve a cor do ponto, Esc cancela.</summary>
    private static Color? Eyedrop(Window owner)
    {
        Color? picked = null;
        var vs = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);

        var veil = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
            Topmost = true,
            ShowInTaskbar = false,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = vs.Left,
            Top = vs.Top,
            Width = vs.Width,
            Height = vs.Height,
            Cursor = Cursors.Cross
        };

        var swatch = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(11),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(2)
        };
        var label = new TextBlock { Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        var tip = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(230, 20, 22, 46)),
            Padding = new Thickness(8),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { swatch, label } },
            IsHitTestVisible = false
        };
        var canvas = new Canvas();
        canvas.Children.Add(tip);
        veil.Content = canvas;

        Color? Sample()
        {
            if (!GetCursorPos(out var p)) return null;
            var dc = GetDC(IntPtr.Zero);
            if (dc == IntPtr.Zero) return null;
            try
            {
                var px = GetPixel(dc, p.X, p.Y);
                if (px == 0xFFFFFFFF) return null;
                return Color.FromRgb((byte)(px & 0xFF), (byte)((px >> 8) & 0xFF), (byte)((px >> 16) & 0xFF));
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }

        veil.MouseMove += (_, e) =>
        {
            var pos = e.GetPosition(canvas);
            Canvas.SetLeft(tip, pos.X + 20);
            Canvas.SetTop(tip, pos.Y + 20);
            if (Sample() is Color c)
            {
                swatch.Background = new SolidColorBrush(c);
                label.Text = Hex(c);
            }
        };
        veil.MouseLeftButtonDown += (_, _) =>
        {
            picked = Sample();
            veil.DialogResult = true;
        };
        veil.MouseRightButtonDown += (_, _) => veil.DialogResult = false;
        veil.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) veil.DialogResult = false;
        };
        veil.Owner = owner;
        veil.ShowDialog();
        return picked;
    }
}
