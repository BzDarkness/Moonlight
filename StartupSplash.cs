using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MoonlightLauncher;

/// <summary>
/// Tela de abertura: uma janelinha escura com o logo do launcher e uma barra de carregamento de verdade
/// ("Moonlight Launcher :: 96% :: Carregando versões…"). Ela roda na SUA PRÓPRIA thread, então a barra continua
/// andando suave mesmo enquanto o launcher monta a interface. Não treme, não pisca.
///   StartupSplash.Start()            → abre (App.OnStartup)
///   StartupSplash.Report(%, texto)   → avança a barra (de qualquer thread)
///   await StartupSplash.FinishAsync()→ completa a barra, some com um fade e só então devolve o controle
/// </summary>
internal static class StartupSplash
{
    private static readonly object Gate = new();
    private static Dispatcher? _dispatcher;
    private static SplashWindow? _window;
    private static TaskCompletionSource<bool> _done = NewDone();
    private static volatile bool _active;
    private static volatile bool _finishing;
    private static double _lastPercent = 1;
    private static string _lastStatus = "Iniciando…";

    private static TaskCompletionSource<bool> NewDone() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static bool Active => _active;

    public static void Start()
    {
        lock (Gate)
        {
            if (_active) return;
            _active = true;
            _finishing = false;
            _lastPercent = 1;
            _lastStatus = "Iniciando…";
            _done = NewDone();
        }

        try
        {
            var choice = LogoStore.ReadChoice();
            var light = Perf.Light;
            var thread = new Thread(() => Run(choice, light)) { IsBackground = true, Name = "MoonlightSplash" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        catch (Exception ex)
        {
            LauncherLog.Write("A tela de abertura não abriu (o launcher abre normalmente)", ex);
            _active = false;
            _done.TrySetResult(true);
        }
    }

    private static void Run(string choice, bool light)
    {
        Dispatcher? disp = null;
        try
        {
            disp = Dispatcher.CurrentDispatcher;
            disp.UnhandledException += (_, e) =>
            {
                LauncherLog.Write("Erro na tela de abertura", e.Exception);
                e.Handled = true;
            };

            var win = new SplashWindow(choice, light);
            var d = disp;
            win.Closed += (_, _) =>
            {
                _active = false;
                _done.TrySetResult(true);
                d.BeginInvokeShutdown(DispatcherPriority.Background);
            };

            lock (Gate)
            {
                _dispatcher = disp;
                _window = win;
            }

            win.Show();
            win.SetProgress(_lastPercent, _lastStatus);
            if (_finishing) win.Finish(); // o launcher já terminou antes de a janela nascer

            Dispatcher.Run();
        }
        catch (Exception ex)
        {
            LauncherLog.Write("A tela de abertura falhou (o launcher abre normalmente)", ex);
        }
        finally
        {
            lock (Gate)
            {
                if (ReferenceEquals(_dispatcher, disp))
                {
                    _dispatcher = null;
                    _window = null;
                }
            }
            _active = false;
            _done.TrySetResult(true);
        }
    }

    /// <summary>Avança a barra. Só sobe (nunca volta). Pode ser chamado de qualquer thread.</summary>
    public static void Report(double percent, string? status = null)
    {
        if (!_active || _finishing) return;

        if (percent > _lastPercent) _lastPercent = Math.Min(100, percent);
        if (!string.IsNullOrEmpty(status)) _lastStatus = status!;

        Dispatcher? d;
        SplashWindow? w;
        lock (Gate) { d = _dispatcher; w = _window; }
        if (d == null || w == null) return;

        var p = _lastPercent;
        var s = _lastStatus;
        try { d.InvokeAsync(() => w.SetProgress(p, s)); }
        catch { /* a janela já estava fechando */ }
    }

    /// <summary>Completa a barra até 100%, some com um fade e só volta quando a janelinha já fechou.</summary>
    public static async Task FinishAsync()
    {
        if (!_active) return;
        _finishing = true;

        Dispatcher? d;
        SplashWindow? w;
        TaskCompletionSource<bool> done;
        lock (Gate) { d = _dispatcher; w = _window; done = _done; }

        if (d != null && w != null)
        {
            try { _ = d.InvokeAsync(() => w.Finish()); }
            catch { done.TrySetResult(true); }
        }

        // Nunca prende o launcher: se algo der errado, segue depois de 5 s.
        await Task.WhenAny(done.Task, Task.Delay(5000));
    }

    /// <summary>Fecha na hora, sem animação (usado quando dá erro e uma mensagem precisa aparecer na frente).</summary>
    public static void Abort()
    {
        if (!_active) return;
        _finishing = true;

        Dispatcher? d;
        SplashWindow? w;
        lock (Gate) { d = _dispatcher; w = _window; }
        try
        {
            if (d != null && w != null) d.InvokeAsync(() => w.Close());
        }
        catch { /* já estava fechando */ }
    }

    /// <summary>Mostra a abertura rapidinho (botão "Ver a abertura" do seletor de logo).</summary>
    public static async Task PreviewAsync()
    {
        if (_active) return;
        Start();

        var steps = new (double Percent, string Text)[]
        {
            (18, "Carregando a interface…"), (46, "Carregando contas…"), (74, "Carregando versões…"), (94, "Quase pronto…")
        };
        foreach (var (percent, text) in steps)
        {
            await Task.Delay(420);
            Report(percent, text);
        }

        await Task.Delay(300);
        await FinishAsync();
    }
}

/// <summary>A janelinha da abertura (montada em código, sem XAML). Só vive dentro da thread da StartupSplash.</summary>
internal sealed class SplashWindow : Window
{
    private const double MinShowSeconds = 1.15;   // fica um tempinho na tela, para a barra ser vista

    private readonly Border _track;
    private readonly Border _fill;
    private readonly TextBlock _titleText;
    private readonly TextBlock _statusText;
    private readonly TextBlock _percentText;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private double _shown, _target = 1, _lastTime;
    private int _lastWholePercent = -1;
    private string _status = "Iniciando…";
    private bool _finishing, _closing;

    private static SolidColorBrush Br(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public SplashWindow(string logoChoice, bool light)
    {
        Title = "Moonlight Launcher";
        Width = 560;
        Height = 232;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        FontFamily = new FontFamily("Segoe UI");
        Opacity = 0;

        var logo = LogoStore.Load(logoChoice);

        // ---------- cartão ----------
        var card = new Border
        {
            Margin = new Thickness(16),
            CornerRadius = new CornerRadius(14),
            Background = new LinearGradientBrush(Color.FromRgb(0x1C, 0x18, 0x3C), Color.FromRgb(0x0F, 0x0E, 0x22), 90),
            BorderBrush = Br("#3C3578"),
            BorderThickness = new Thickness(1)
        };
        if (!light)
            card.Effect = new DropShadowEffect
            {
                BlurRadius = 22, ShadowDepth = 0, Opacity = 0.55, Color = Color.FromRgb(0x7C, 0x5C, 0xFF)
            };

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        card.Child = layout;

        // ---------- barra de título (arrasta a janela; minimizar e fechar) ----------
        var titleBar = new Border
        {
            Background = Br("#14FFFFFF"),
            CornerRadius = new CornerRadius(13, 13, 0, 0)
        };
        titleBar.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState != MouseButtonState.Pressed) return;
            try { DragMove(); } catch { /* soltou antes de arrastar */ }
        };

        var titleGrid = new Grid();
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        titleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var smallLogo = new Image
        {
            Source = logo, Width = 18, Height = 18, Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center
        };
        RenderOptions.SetBitmapScalingMode(smallLogo, BitmapScalingMode.HighQuality);
        titleGrid.Children.Add(smallLogo);

        _titleText = new TextBlock
        {
            Text = "Moonlight Launcher :: 0% :: Iniciando…",
            FontSize = 12,
            Foreground = Br("#D8D4F7"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(_titleText, 1);
        titleGrid.Children.Add(_titleText);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(WinButton("—", false, () => WindowState = WindowState.Minimized));
        buttons.Children.Add(WinButton("✕", true, () => Environment.Exit(0)));
        Grid.SetColumn(buttons, 2);
        titleGrid.Children.Add(buttons);

        titleBar.Child = titleGrid;
        layout.Children.Add(titleBar);

        // ---------- corpo: logo + status + barra ----------
        var body = new Grid { Margin = new Thickness(26, 6, 26, 20) };
        Grid.SetRow(body, 1);
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var logoHost = new Grid { Width = 96, Height = 96, Margin = new Thickness(0, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
        logoHost.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 130,
            Height = 130,
            IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(0x55, 0x8F, 0x7B, 0xFF), Color.FromArgb(0x00, 0x8F, 0x7B, 0xFF))
        });
        var bigLogo = new Image { Source = logo, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(bigLogo, BitmapScalingMode.HighQuality);
        logoHost.Children.Add(bigLogo);
        body.Children.Add(logoHost);

        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(right, 1);

        _statusText = new TextBlock
        {
            Text = "Iniciando…",
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 10),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        right.Children.Add(_statusText);

        // Barra: trilho escuro + preenchimento violeta → rosa (nada de azul) com um brilho no topo.
        _track = new Border
        {
            Height = 24,
            CornerRadius = new CornerRadius(12),
            Background = Br("#241F47"),
            BorderBrush = Br("#3E3779"),
            BorderThickness = new Thickness(1)
        };

        var gloss = new Border
        {
            Height = 8,
            Margin = new Thickness(7, 2, 7, 0),
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(4),
            Background = new LinearGradientBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 90)
        };

        _fill = new Border
        {
            Width = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(11),
            Child = gloss,
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 0),
                GradientStops =
                {
                    new GradientStop(Color.FromRgb(0x7B, 0x5C, 0xFF), 0),
                    new GradientStop(Color.FromRgb(0xB6, 0x5C, 0xFF), 0.55),
                    new GradientStop(Color.FromRgb(0xFF, 0x6F, 0xD8), 1)
                }
            }
        };
        if (!light)
            _fill.Effect = new DropShadowEffect
            {
                BlurRadius = 14, ShadowDepth = 0, Opacity = 0.7, Color = Color.FromRgb(0xB6, 0x5C, 0xFF)
            };
        _track.Child = _fill;
        right.Children.Add(_track);

        var foot = new Grid { Margin = new Thickness(2, 9, 2, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.Children.Add(new TextBlock
        {
            Text = "Moonlight Launcher " + Updater.CurrentText,
            FontSize = 11,
            Foreground = Br("#8E88C4")
        });
        _percentText = new TextBlock
        {
            Text = "0%", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Br("#CFC8FF")
        };
        Grid.SetColumn(_percentText, 1);
        foot.Children.Add(_percentText);
        right.Children.Add(foot);

        body.Children.Add(right);
        layout.Children.Add(body);
        Content = card;

        // ---------- animação da barra (a cada quadro, nesta thread) ----------
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(light ? 33 : 16) };
        _timer.Tick += Tick;

        Loaded += (_, _) =>
        {
            _lastTime = _clock.Elapsed.TotalSeconds;
            _timer.Start();
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        };

        // Trava de segurança: se por algum motivo ninguém fechar a abertura, ela se fecha sozinha.
        var safety = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(45) };
        safety.Tick += (_, _) => { safety.Stop(); Finish(); };
        safety.Start();
    }

    private static Border WinButton(string glyph, bool danger, Action click)
    {
        var text = new TextBlock
        {
            Text = glyph, FontSize = 12, Foreground = Br("#D8D4F7"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var b = new Border { Width = 46, Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = text };
        var hover = danger ? Br("#E5484D") : Br("#26FFFFFF");
        b.MouseEnter += (_, _) => b.Background = hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonDown += (_, e) => e.Handled = true;   // não começa a arrastar a janela
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            click();
        };
        return b;
    }

    /// <summary>A barra só sobe: o alvo é o maior valor já pedido.</summary>
    public void SetProgress(double percent, string status)
    {
        if (_finishing) return;
        if (percent > _target) _target = Math.Min(100, percent);
        if (!string.IsNullOrEmpty(status))
        {
            _status = status;
            _statusText.Text = status;
            _lastWholePercent = -1;   // força atualizar o título
        }
    }

    /// <summary>Manda a barra até o fim; quando chegar (e o tempo mínimo passar) a janela some com um fade.</summary>
    public void Finish()
    {
        if (_finishing) return;
        _finishing = true;
        _target = 100;
        _status = "Tudo pronto!";
        _statusText.Text = "Tudo pronto!";
        _lastWholePercent = -1;
    }

    private void Tick(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var dt = Math.Min(0.1, Math.Max(0, now - _lastTime));
        _lastTime = now;

        if (_shown < _target)
        {
            // Aproxima do alvo com suavidade (e nunca fica parada).
            _shown = Math.Min(_target, _shown + Math.Max((_target - _shown) * 5.5 * dt, 9 * dt));
        }
        else if (!_finishing && _shown < Math.Min(_target + 6, 96))
        {
            _shown += 2.5 * dt;   // um respiro: a barra continua andando devagar durante etapas longas
        }

        Redraw();

        if (_finishing && !_closing && _shown >= 99.9 && now >= MinShowSeconds)
        {
            _closing = true;
            _timer.Stop();
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(240)) { BeginTime = TimeSpan.FromMilliseconds(160) };
            fade.Completed += (_, _) => Close();
            BeginAnimation(OpacityProperty, fade);
        }
    }

    private void Redraw()
    {
        var pct = Math.Clamp(_shown, 0, 100);
        var trackWidth = _track.ActualWidth > 4 ? _track.ActualWidth - 2 : 330;
        _fill.Width = pct < 0.5 ? 0 : Math.Max(24, trackWidth * pct / 100);

        var whole = (int)Math.Floor(pct);
        if (whole == _lastWholePercent) return;
        _lastWholePercent = whole;
        _percentText.Text = whole + "%";
        _titleText.Text = $"Moonlight Launcher :: {whole}% :: {_status}";
    }
}
