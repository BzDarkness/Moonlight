using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MoonlightLauncher;

/// <summary>
/// Modo BEAUTIFUL: interface nova, bonita e cheia de detalhes. Céu com estrelas que piscam, estrelas cadentes e brilhos
/// lentos ao fundo; menu lateral com uma "pílula" que desliza até a aba escolhida; troca de abas com animação
/// (a página sai deslizando e a nova entra com fade, deslize e zoom suave); cartões que aparecem em sequência.
/// Abas: Início, Jogar, Versões, Mods (legendas em inglês ⇄ português, sem mexer nos nomes) e Ajustes.
/// Como o modo Leve, esta janela só mostra e pede: contas, versões e o jogo continuam na MainWindow (escondida).
/// </summary>
public sealed class BeautifulWindow : Window
{
    private readonly MainWindow _main;

    // ---------- Cores ----------
    private const string Pink = "#F472B6";
    private const string Violet = "#9B5CF0";
    private const string TextC = "#F2F4FF";
    private const string MutedC = "#9AA0C8";
    private const string SoftC = "#C9CDE8";

    private static readonly FontFamily Mdl = new("Segoe MDL2 Assets");

    private static SolidColorBrush B(string hex) => LiteWindow.Rgb(hex);

    // ---------- Fundo animado ----------
    private readonly Canvas _bg = new() { IsHitTestVisible = false };
    private readonly List<(Ellipse Dot, double Nx, double Ny)> _stars = new();
    private readonly List<(IAnimatable Target, DependencyProperty Prop, AnimationTimeline Anim)> _loops = new();
    private readonly Random _rng = new();
    private readonly DispatcherTimer _shootTimer;
    private Ellipse? _orbA;
    private Ellipse? _orbB;
    private bool _fx = true;

    // ---------- Navegação ----------
    private sealed class NavItem
    {
        public string Title = "";
        public string Glyph = "";
        public Func<FrameworkElement> Build = null!;
        public FrameworkElement? Page;
        public Action? OnShow;
        public Button Btn = null!;
        public TextBlock Icon = null!;
        public TextBlock Label = null!;
    }

    private readonly List<NavItem> _nav = new();
    private readonly Grid _host = new() { ClipToBounds = true };
    private readonly TranslateTransform _pillT = new();
    private FrameworkElement? _current;
    private int _currentIndex = -1;
    private Border _sidebar = null!;
    private readonly TranslateTransform _sideT = new();

    // ---------- Conta / jogo ----------
    private readonly ComboBox _accountBox = new();
    private readonly ComboBox _loaderBox = new();
    private readonly ComboBox _versionBox = new();
    private readonly CheckBox _onlyInstalled = new();
    private readonly CheckBox _hideOnPlay = new();
    private readonly List<Button> _playButtons = new();
    private readonly List<ProgressBar> _bars = new();
    private readonly List<TextBlock> _statuses = new();
    private readonly TextBlock _chipName = new();
    private readonly TextBlock _chipType = new();
    private readonly TextBlock _chipInitial = new();
    private readonly DispatcherTimer _timer;
    private bool _updating;
    private bool _wasBusy;
    private string _lastStatus = "";

    // ---------- Início ----------
    private readonly TextBlock _homeGreeting = new();
    private readonly TextBlock _homeChips = new();
    private readonly TextBlock _statVersion = new();
    private readonly TextBlock _statInstalled = new();
    private readonly TextBlock _statMods = new();
    private readonly TextBlock _statRam = new();

    // ---------- Jogar ----------
    private readonly TextBlock _playVersionBig = new();
    private readonly TextBlock _playLoaderDesc = new();
    private readonly TextBlock _ramLabel = new();
    private Slider? _ramSlider;

    // ---------- Versões ----------
    private WrapPanel? _verWrap;
    private TextBox? _verSearch;
    private bool _verOnlyInstalled;
    private string _verSig = "";
    private readonly Dictionary<string, Border> _verCards = new();
    private TextBlock? _verCount;

    // ---------- Mods ----------
    private string _modsType = "mod";
    private string _modsSource = "Modrinth";
    private string _modsLoader = "fabric";
    private int _modsPage;
    private int _modsTotal;
    private int _modsSearchId;
    private string _modsSyncedMc = "";
    private bool _modsFirst = true;
    private TextBox? _modsQuery;
    private TextBox? _modsMc;
    private WrapPanel? _modsWrap;
    private ScrollViewer? _modsScroll;
    private TextBlock? _modsStatus;
    private TextBlock? _modsPageText;
    private Button? _modsPrev;
    private Button? _modsNext;
    private FrameworkElement? _modsLoaderBox;
    private Seg? _loaderSeg;
    private static readonly string[] ModLoaders = { "fabric", "forge", "neoforge", "quilt" };
    private bool _ptOn;
    private CancellationTokenSource _trCts = new();
    private readonly List<(ContentItem Item, TextBlock Desc, TextBlock Badge)> _modCards = new();

    internal bool Switching { get; set; }

    public BeautifulWindow(MainWindow main)
    {
        _main = main;
        _ptOn = main.BeautyPt;
        _fx = main.BeautyFx;

        Title = "Moonlight Launcher " + Updater.CurrentText + " [Beautiful]";
        Width = 1220;
        Height = 740;
        MinWidth = 1000;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = B("#060814");
        Foreground = B(TextC);
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/icon.ico")); }
        catch { /* sem ícone: não é crítico */ }

        var root = new Grid();
        root.Children.Add(BuildBackground());

        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _sidebar = BuildSidebar();
        _sidebar.RenderTransform = _sideT;
        layout.Children.Add(_sidebar);

        _host.Margin = new Thickness(8, 22, 26, 22);
        Grid.SetColumn(_host, 1);
        layout.Children.Add(_host);
        root.Children.Add(layout);
        Content = root;

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
        _timer.Tick += (_, _) => Tick();

        _shootTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        _shootTimer.Tick += (_, _) =>
        {
            ShootingStar();
            _shootTimer.Interval = TimeSpan.FromSeconds(5 + _rng.NextDouble() * 6);
        };

        Loaded += (_, _) =>
        {
            RefreshAccounts();
            RefreshVersions();
            Tick();
            _timer.Start();
            SetFx(_fx);
            Navigate(0);
            PlayIntro();
        };
        IsVisibleChanged += (_, _) => UpdateRunning();
        StateChanged += (_, _) => UpdateRunning();
        PreviewKeyDown += OnKeys;
        Closed += (_, _) =>
        {
            _timer.Stop();
            _shootTimer.Stop();
            _trCts.Cancel();
            Translator.Flush();
            if (!Switching) _main.Close(); // fechar a janela bonita fecha o launcher
        };
    }

    // =====================================================================
    //  Fundo
    // =====================================================================

    private UIElement BuildBackground()
    {
        var g = new Grid { IsHitTestVisible = false };
        g.Children.Add(new Border
        {
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromRgb(0x0B, 0x0D, 0x24), 0),
                new GradientStop(Color.FromRgb(0x07, 0x09, 0x1A), 0.55),
                new GradientStop(Color.FromRgb(0x10, 0x08, 0x22), 1)
            }, 60)
        });

        _orbA = Orb("#5B3FD0");
        _orbB = Orb("#C2368E");
        _bg.Children.Add(_orbA);
        _bg.Children.Add(_orbB);
        Canvas.SetLeft(_orbA, -180);
        Canvas.SetTop(_orbA, -200);

        var ta = new TranslateTransform();
        var tb = new TranslateTransform();
        _orbA.RenderTransform = ta;
        _orbB.RenderTransform = tb;
        Loop(ta, TranslateTransform.XProperty, 0, 90, 16);
        Loop(ta, TranslateTransform.YProperty, 0, 60, 21);
        Loop(tb, TranslateTransform.XProperty, 0, -80, 19);
        Loop(tb, TranslateTransform.YProperty, 0, -50, 14);

        for (var i = 0; i < 90; i++)
        {
            var size = 1 + _rng.NextDouble() * 1.9;
            var dot = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = i % 9 == 0 ? B("#FBCFE8") : Brushes.White,
                Opacity = 0.2 + _rng.NextDouble() * 0.6
            };
            _stars.Add((dot, _rng.NextDouble(), _rng.NextDouble()));
            _bg.Children.Add(dot);
            Loop(dot, OpacityProperty, 0.12, 0.95, 1.4 + _rng.NextDouble() * 3.2, _rng.NextDouble() * 3);
        }

        _bg.SizeChanged += (_, _) => PlaceStars();
        g.Children.Add(_bg);

        // Véu que escurece as bordas, só para o texto ficar sempre legível.
        g.Children.Add(new Border
        {
            Background = new RadialGradientBrush(Color.FromArgb(0x00, 0, 0, 0), Color.FromArgb(0x70, 0, 0, 0))
            {
                Center = new Point(0.5, 0.45),
                RadiusX = 0.85,
                RadiusY = 0.85
            }
        });
        return g;
    }

    private static Ellipse Orb(string hex)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        return new Ellipse
        {
            Width = 620,
            Height = 620,
            Opacity = 0.34,
            Fill = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B))
        };
    }

    private void PlaceStars()
    {
        var w = _bg.ActualWidth;
        var h = _bg.ActualHeight;
        foreach (var (dot, nx, ny) in _stars)
        {
            Canvas.SetLeft(dot, nx * w);
            Canvas.SetTop(dot, ny * h);
        }
        if (_orbB != null)
        {
            Canvas.SetLeft(_orbB, w - 420);
            Canvas.SetTop(_orbB, h - 380);
        }
    }

    // Anima uma propriedade em vai-e-volta para sempre; guarda a animação para poder pausar (janela escondida/minimizada).
    private void Loop(IAnimatable target, DependencyProperty prop, double from, double to, double seconds,
        double delay = 0, bool reverse = true)
    {
        var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds))
        {
            AutoReverse = reverse,
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = TimeSpan.FromSeconds(delay)
        };
        if (reverse) a.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
        _loops.Add((target, prop, a));
        if (_fx) target.BeginAnimation(prop, a);
    }

    private void SetFx(bool on)
    {
        _fx = on;
        foreach (var (target, prop, anim) in _loops)
            target.BeginAnimation(prop, on ? anim : null);

        _bg.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        UpdateRunning();
    }

    // Janela escondida ou minimizada: nada fica animando (nem o relógio das estrelas cadentes).
    private void UpdateRunning()
    {
        var running = IsVisible && WindowState != WindowState.Minimized;
        if (running && _fx) _shootTimer.Start(); else _shootTimer.Stop();
        if (running) _timer.Start(); else _timer.Stop();

        foreach (var (target, prop, anim) in _loops)
            target.BeginAnimation(prop, running && _fx ? anim : null);
    }

    private void ShootingStar()
    {
        if (!_fx || _bg.ActualWidth < 300) return;

        var star = new Rectangle
        {
            Width = 130,
            Height = 2,
            RadiusX = 1,
            RadiusY = 1,
            Opacity = 0,
            Fill = new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0xE6, 0xFF, 0xE4, 0xF6), 0)
        };
        var move = new TranslateTransform();
        var tilt = new RotateTransform(28);
        var group = new TransformGroup();
        group.Children.Add(tilt);
        group.Children.Add(move);
        star.RenderTransform = group;

        Canvas.SetLeft(star, _rng.NextDouble() * _bg.ActualWidth * 0.6);
        Canvas.SetTop(star, _rng.NextDouble() * _bg.ActualHeight * 0.4);
        _bg.Children.Add(star);

        var dur = TimeSpan.FromMilliseconds(950);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 560, dur) { EasingFunction = ease });
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 298, dur) { EasingFunction = ease });
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(475)) { AutoReverse = true };
        fade.Completed += (_, _) => _bg.Children.Remove(star);
        star.BeginAnimation(OpacityProperty, fade);
    }

    // =====================================================================
    //  Estilos e pecinhas
    // =====================================================================

    private const string NavBtnXaml = "<Style " + LiteWindow.Ns + " TargetType='Button'>" +
        "<Setter Property='Foreground' Value='#C9CDE8'/><Setter Property='Cursor' Value='Hand'/>" +
        "<Setter Property='Focusable' Value='False'/>" +
        "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>" +
        "<Border x:Name='Bd' Background='Transparent' CornerRadius='12'>" +
        "<ContentPresenter HorizontalAlignment='@HA' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/></Border>" +
        "<ControlTemplate.Triggers>" +
        "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#18FFFFFF'/></Trigger>" +
        "<Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Background' Value='#2AFFFFFF'/></Trigger>" +
        "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>" +
        "</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";

    private static Style NavStyle(string align) => LiteWindow.ParseStyle(NavBtnXaml, ("@HA", align));

    private static TextBlock Txt(string text, double size, string color, FontWeight? weight = null, bool wrap = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = B(color),
        FontWeight = weight ?? FontWeights.Normal,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
    };

    private static Border Card(UIElement child, double pad = 20, double radius = 18) => new()
    {
        CornerRadius = new CornerRadius(radius),
        Padding = new Thickness(pad),
        BorderThickness = new Thickness(1),
        Background = new LinearGradientBrush(Color.FromArgb(0xC8, 0x1B, 0x1D, 0x3C), Color.FromArgb(0xB4, 0x11, 0x13, 0x29), 90),
        BorderBrush = new LinearGradientBrush(Color.FromArgb(0x5A, 0xF4, 0x9A, 0xD0), Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), 90),
        Child = child
    };

    private static TextBlock FieldLabel(string text, double top = 0) => new()
    {
        Text = text,
        FontSize = 10.5,
        FontWeight = FontWeights.SemiBold,
        Foreground = B(Pink),
        Margin = new Thickness(2, top, 0, 6)
    };

    private static Border Header(string title, string sub)
    {
        var s = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        s.Children.Add(Txt(title, 30, "#FFFFFF", FontWeights.Bold));
        s.Children.Add(new TextBlock
        {
            Text = sub,
            FontSize = 13,
            Foreground = B("#E58FC3"),
            Margin = new Thickness(2, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        return new Border { Child = s, Margin = new Thickness(0, 0, 0, 16) };
    }

    private void StyleCombo(ComboBox box, string tip)
    {
        box.Style = LiteWindow.ParseStyle(LiteWindow.ComboXaml);
        box.ItemContainerStyle = LiteWindow.ParseStyle(LiteWindow.ComboItemXaml);
        box.Height = 40;
        box.FontSize = 14;
        box.ToolTip = tip;
    }

    // Campo de texto com dica dentro e borda que acende ao focar.
    private static Border Field(out TextBox tb, string hint, double width = double.NaN)
    {
        var box = new TextBox
        {
            Background = Brushes.Transparent,
            Foreground = B(TextC),
            CaretBrush = B(Pink),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(12, 0, 12, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            FontSize = 14,
            Height = 38
        };
        var hintText = new TextBlock
        {
            Text = hint,
            Foreground = B("#7C82AB"),
            FontSize = 14,
            Margin = new Thickness(13, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        box.TextChanged += (_, _) => hintText.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var g = new Grid();
        g.Children.Add(box);
        g.Children.Add(hintText);

        var border = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = B("#2AFFFFFF"),
            BorderBrush = B("#38FFFFFF"),
            BorderThickness = new Thickness(1),
            Child = g
        };
        if (!double.IsNaN(width)) border.Width = width;
        box.GotKeyboardFocus += (_, _) => border.BorderBrush = B("#AAF472B6");
        box.LostKeyboardFocus += (_, _) => border.BorderBrush = B("#38FFFFFF");
        tb = box;
        return border;
    }

    private sealed class Seg
    {
        public FrameworkElement Root = null!;
        public Action<int> Select = null!;
    }

    // Seletor em pílula: o destaque desliza até a opção escolhida.
    private Seg Segmented(string[] labels, int selected, double cellWidth, Action<int> onChange)
    {
        var tt = new TranslateTransform(selected * cellWidth, 0);
        var hi = new Border
        {
            Width = cellWidth - 6,
            Margin = new Thickness(3),
            HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(9),
            Background = new LinearGradientBrush(Color.FromRgb(0xF0, 0x60, 0x9E), Color.FromRgb(0x9B, 0x5C, 0xF0), 0),
            RenderTransform = tt
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var texts = new List<TextBlock>();
        var style = NavStyle("Center");
        var seg = new Seg();

        void Set(int i, bool animate)
        {
            var anim = new DoubleAnimation(i * cellWidth, TimeSpan.FromMilliseconds(animate ? 380 : 1))
            {
                EasingFunction = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut }
            };
            tt.BeginAnimation(TranslateTransform.XProperty, anim);
            for (var k = 0; k < texts.Count; k++)
                texts[k].Foreground = B(k == i ? "#FFFFFF" : SoftC);
        }

        for (var i = 0; i < labels.Length; i++)
        {
            var idx = i;
            var t = Txt(labels[i], 13, SoftC, FontWeights.SemiBold);
            texts.Add(t);
            var b = new Button { Width = cellWidth, Height = 38, Style = style, Content = t };
            b.Click += (_, _) =>
            {
                Set(idx, true);
                onChange(idx);
            };
            panel.Children.Add(b);
        }

        var grid = new Grid { Width = cellWidth * labels.Length, Height = 38 };
        grid.Children.Add(hi);
        grid.Children.Add(panel);
        Set(selected, false);

        seg.Root = new Border
        {
            CornerRadius = new CornerRadius(12),
            Background = B("#22FFFFFF"),
            BorderBrush = B("#33FFFFFF"),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = grid
        };
        seg.Select = i => Set(i, true);
        return seg;
    }

    // Faz um elemento aparecer: sobe de leve e ganha opacidade (com atraso, para entrar em sequência).
    private static void Reveal(UIElement e, double delayMs, double dy = 18)
    {
        var tt = new TranslateTransform(0, dy);
        e.RenderTransform = tt;
        e.Opacity = 0;
        var begin = TimeSpan.FromMilliseconds(delayMs);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        e.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380)) { BeginTime = begin, EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, TimeSpan.FromMilliseconds(480)) { BeginTime = begin, EasingFunction = ease });
    }

    private static void RevealChildren(Panel p, double stepMs = 70)
    {
        var i = 0;
        foreach (UIElement c in p.Children) Reveal(c, 40 + i++ * stepMs);
    }

    // Ao passar o mouse o cartão cresce um pouquinho.
    private static void HoverLift(FrameworkElement e, double scale = 1.035)
    {
        var st = new ScaleTransform(1, 1);
        e.RenderTransform = st;
        e.RenderTransformOrigin = new Point(0.5, 0.5);
        void To(double v)
        {
            var a = new DoubleAnimation(v, TimeSpan.FromMilliseconds(160)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        e.MouseEnter += (_, _) => To(scale);
        e.MouseLeave += (_, _) => To(1);
    }

    private static ScrollViewer Scroll(UIElement child) => new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Content = child
    };

    // =====================================================================
    //  Menu lateral e troca de abas
    // =====================================================================

    private const double NavPitch = 52;

    private Border BuildSidebar()
    {
        var stack = new Grid();
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Marca
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 0, 26) };
        var logo = LiteWindow.LoadImage("pack://application:,,,/Assets/logo.png", 96);
        if (logo != null)
        {
            var img = new Image { Source = logo, Width = 44, Height = 44, Margin = new Thickness(0, 0, 12, 0) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            brand.Children.Add(img);
        }
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Txt("MOONLIGHT", 20, "#FFFFFF", FontWeights.Bold));
        names.Children.Add(new TextBlock
        {
            Text = "B E A U T I F U L",
            FontSize = 9.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = B(Pink),
            Margin = new Thickness(1, 1, 0, 0)
        });
        brand.Children.Add(names);
        stack.Children.Add(brand);

        // Abas
        _nav.Add(new NavItem { Title = "Início", Glyph = "\uE80F", Build = BuildHome, OnShow = RefreshHome });
        _nav.Add(new NavItem { Title = "Jogar", Glyph = "\uE768", Build = BuildPlay, OnShow = RefreshPlayInfo });
        _nav.Add(new NavItem { Title = "Versões", Glyph = "\uE8F1", Build = BuildVersions, OnShow = RefreshVersionsPage });
        _nav.Add(new NavItem { Title = "Mods", Glyph = "\uE74C", Build = BuildMods, OnShow = OnModsShown });
        _nav.Add(new NavItem { Title = "Ajustes", Glyph = "\uE713", Build = BuildSettings });

        var navGrid = new Grid();
        var pill = new Grid { Height = 46, VerticalAlignment = VerticalAlignment.Top, RenderTransform = _pillT };
        pill.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            BorderBrush = B("#55F9A8D4"),
            Background = new LinearGradientBrush(Color.FromArgb(0x55, 0xF0, 0x60, 0x9E), Color.FromArgb(0x40, 0x9B, 0x5C, 0xF0), 0)
        });
        pill.Children.Add(new Border
        {
            Width = 4,
            Height = 22,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 0),
            Background = B(Pink)
        });
        navGrid.Children.Add(pill);

        var list = new StackPanel();
        var style = NavStyle("Left");
        for (var i = 0; i < _nav.Count; i++)
        {
            var idx = i;
            var it = _nav[i];
            it.Icon = new TextBlock
            {
                Text = it.Glyph,
                FontFamily = Mdl,
                FontSize = 17,
                Width = 26,
                Foreground = B(MutedC),
                VerticalAlignment = VerticalAlignment.Center
            };
            it.Label = Txt(it.Title, 15, SoftC, FontWeights.SemiBold);
            it.Label.VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(it.Icon);
            row.Children.Add(it.Label);
            it.Label.Margin = new Thickness(8, 0, 0, 0);

            it.Btn = new Button
            {
                Height = 46,
                Margin = new Thickness(0, 0, 0, NavPitch - 46),
                Padding = new Thickness(18, 0, 0, 0),
                Style = style,
                Content = row,
                ToolTip = it.Title + "  (Ctrl+" + (i + 1) + ")"
            };
            it.Btn.Click += (_, _) => Navigate(idx);
            list.Children.Add(it.Btn);
        }
        navGrid.Children.Add(list);
        Grid.SetRow(navGrid, 1);
        stack.Children.Add(navGrid);

        // Conta (clicável)
        _chipInitial.FontSize = 16;
        _chipInitial.FontWeight = FontWeights.Bold;
        _chipInitial.Foreground = Brushes.White;
        _chipInitial.HorizontalAlignment = HorizontalAlignment.Center;
        _chipInitial.VerticalAlignment = VerticalAlignment.Center;
        var avatar = new Border
        {
            Width = 38,
            Height = 38,
            CornerRadius = new CornerRadius(19),
            Background = new LinearGradientBrush(Color.FromRgb(0xF0, 0x60, 0x9E), Color.FromRgb(0x9B, 0x5C, 0xF0), 45),
            Child = _chipInitial,
            Margin = new Thickness(0, 0, 10, 0)
        };
        _chipName.FontSize = 13.5;
        _chipName.FontWeight = FontWeights.SemiBold;
        _chipName.Foreground = Brushes.White;
        _chipName.TextTrimming = TextTrimming.CharacterEllipsis;
        _chipName.MaxWidth = 130;
        _chipType.FontSize = 10.5;
        _chipType.Foreground = B(MutedC);
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        who.Children.Add(_chipName);
        who.Children.Add(_chipType);
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal };
        chipRow.Children.Add(avatar);
        chipRow.Children.Add(who);

        var chip = new Button
        {
            Height = 58,
            Padding = new Thickness(12, 0, 8, 0),
            Style = NavStyle("Left"),
            Content = chipRow,
            ToolTip = "Trocar ou adicionar conta"
        };
        chip.Click += (_, _) => OpenAccounts();

        var bottom = new StackPanel();
        bottom.Children.Add(chip);
        bottom.Children.Add(new TextBlock
        {
            Text = "v" + Updater.CurrentText + "  ·  modo Beautiful",
            FontSize = 10.5,
            Foreground = B("#6E749B"),
            Margin = new Thickness(14, 8, 0, 0)
        });
        Grid.SetRow(bottom, 3);
        stack.Children.Add(bottom);

        return new Border
        {
            Margin = new Thickness(18, 18, 8, 18),
            Padding = new Thickness(14, 22, 14, 14),
            CornerRadius = new CornerRadius(22),
            BorderThickness = new Thickness(1),
            Background = new LinearGradientBrush(Color.FromArgb(0xD2, 0x16, 0x18, 0x34), Color.FromArgb(0xC8, 0x0D, 0x0F, 0x24), 90),
            BorderBrush = new LinearGradientBrush(Color.FromArgb(0x60, 0xF4, 0x9A, 0xD0), Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF), 90),
            Child = stack
        };
    }

    private void MovePill(int index)
    {
        var a = new DoubleAnimation(index * NavPitch, TimeSpan.FromMilliseconds(460))
        {
            EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut }
        };
        _pillT.BeginAnimation(TranslateTransform.YProperty, a);
        for (var i = 0; i < _nav.Count; i++)
        {
            _nav[i].Icon.Foreground = B(i == index ? Pink : MutedC);
            _nav[i].Label.Foreground = B(i == index ? "#FFFFFF" : SoftC);
        }
    }

    private void Navigate(int index)
    {
        if (index < 0 || index >= _nav.Count || index == _currentIndex) return;

        var item = _nav[index];
        item.Page ??= item.Build();
        var page = item.Page;

        var dir = _currentIndex < 0 || index > _currentIndex ? 1 : -1;
        var old = _current;
        _current = page;
        _currentIndex = index;
        MovePill(index);

        // A página que sai desliza para o lado oposto e some.
        if (old != null)
        {
            var ot = new TranslateTransform();
            old.RenderTransform = ot;
            old.IsHitTestVisible = false;
            ot.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -dir * 46, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            });
            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(200));
            fadeOut.Completed += (_, _) =>
            {
                if (!ReferenceEquals(old, _current)) _host.Children.Remove(old);
            };
            old.BeginAnimation(OpacityProperty, fadeOut);
        }

        // A nova entra: desliza, cresce de leve e ganha opacidade.
        page.BeginAnimation(OpacityProperty, null);
        page.IsHitTestVisible = true;
        var st = new ScaleTransform(0.97, 0.97);
        var tt = new TranslateTransform(dir * 54, 0);
        var group = new TransformGroup();
        group.Children.Add(st);
        group.Children.Add(tt);
        page.RenderTransform = group;
        page.RenderTransformOrigin = new Point(0.5, 0.5);
        page.Opacity = 0;
        if (!_host.Children.Contains(page)) _host.Children.Add(page);

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var begin = TimeSpan.FromMilliseconds(old == null ? 0 : 120);
        page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(360)) { BeginTime = begin, EasingFunction = ease });
        tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dir * 54, 0, TimeSpan.FromMilliseconds(520)) { BeginTime = begin, EasingFunction = ease });
        st.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, 1, TimeSpan.FromMilliseconds(520)) { BeginTime = begin, EasingFunction = ease });
        st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, 1, TimeSpan.FromMilliseconds(520)) { BeginTime = begin, EasingFunction = ease });

        item.OnShow?.Invoke();
        if (page is ScrollViewer sv)
        {
            sv.ScrollToTop();
            if (sv.Content is Panel p) RevealChildren(p);
        }
        else if (page is Panel pp) RevealChildren(pp);
    }

    private void OnKeys(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        var i = e.Key - Key.D1;
        if (i >= 0 && i < _nav.Count)
        {
            Navigate(i);
            e.Handled = true;
        }
    }

    // Ao abrir: o menu lateral entra deslizando e o conteúdo aparece logo depois.
    private void PlayIntro()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        _sidebar.Opacity = 0;
        _sidebar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)) { EasingFunction = ease });
        _sideT.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-60, 0, TimeSpan.FromMilliseconds(700)) { EasingFunction = ease });
    }

    // =====================================================================
    //  Aba Início
    // =====================================================================

    private static readonly string[] Tips =
    {
        "Dica: na aba Mods dá para ligar as legendas em português sem mudar o nome de nenhum mod.",
        "Dica: use Ctrl+1 a Ctrl+5 para pular entre as abas.",
        "Dica: versões marcadas com ✔ já estão baixadas e abrem na hora.",
        "Dica: dê no máximo metade da sua RAM ao jogo. Dar tudo costuma causar travadas.",
        "Dica: Fabric é leve e ótimo para mods de desempenho; Forge tem mais mods clássicos.",
        "Dica: a estrela cadente é rara. Fique de olho no céu. 🌠"
    };

    private FrameworkElement BuildHome()
    {
        var stack = new StackPanel();

        // Herói
        var hero = new Grid { Height = 300 };
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        _homeGreeting.FontSize = 36;
        _homeGreeting.FontWeight = FontWeights.Bold;
        _homeGreeting.Foreground = Brushes.White;
        _homeGreeting.TextWrapping = TextWrapping.Wrap;
        left.Children.Add(_homeGreeting);
        left.Children.Add(new TextBlock
        {
            Text = "Pronto para mais uma aventura sob a luz da lua?",
            FontSize = 15,
            Foreground = B("#E58FC3"),
            Margin = new Thickness(2, 6, 0, 16)
        });
        _homeChips.FontSize = 13;
        _homeChips.Foreground = B(SoftC);
        left.Children.Add(Card(_homeChips, 12, 12));
        ((Border)left.Children[left.Children.Count - 1]).HorizontalAlignment = HorizontalAlignment.Left;

        var play = new Button
        {
            Content = "JOGAR  ▶",
            Width = 230,
            Height = 56,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Style = LiteWindow.AccentButton("16", "26")
        };
        play.Click += (_, _) => DoPlay();
        _playButtons.Add(play);
        var breath = new Border { Child = play, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 18, 0, 0) };
        var bs = new ScaleTransform(1, 1);
        breath.RenderTransform = bs;
        breath.RenderTransformOrigin = new Point(0.5, 0.5);
        Loop(bs, ScaleTransform.ScaleXProperty, 1, 1.03, 2.2);
        Loop(bs, ScaleTransform.ScaleYProperty, 1, 1.03, 2.2);
        left.Children.Add(breath);

        var bar = MakeBar();
        bar.Margin = new Thickness(0, 14, 0, 0);
        bar.Width = 330;
        bar.HorizontalAlignment = HorizontalAlignment.Left;
        left.Children.Add(bar);
        var st = MakeStatus();
        st.HorizontalAlignment = HorizontalAlignment.Left;
        st.TextAlignment = TextAlignment.Left;
        left.Children.Add(st);
        hero.Children.Add(left);

        // Lua flutuante com anéis pulsando
        var moon = new Grid { Width = 280, Height = 280, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(moon, 1);
        for (var i = 0; i < 2; i++)
        {
            var ring = new Ellipse
            {
                Width = 190,
                Height = 190,
                Stroke = B(Pink),
                StrokeThickness = 1.5,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            var rs = new ScaleTransform(0.8, 0.8);
            ring.RenderTransform = rs;
            Loop(rs, ScaleTransform.ScaleXProperty, 0.8, 1.5, 3.4, i * 1.7, false);
            Loop(rs, ScaleTransform.ScaleYProperty, 0.8, 1.5, 3.4, i * 1.7, false);
            Loop(ring, OpacityProperty, 0.6, 0, 3.4, i * 1.7, false);
            moon.Children.Add(ring);
        }
        var logo = LiteWindow.LoadImage("pack://application:,,,/Assets/logo.png", 360);
        if (logo != null)
        {
            var img = new Image { Source = logo, Width = 170, Height = 170 };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var ft = new TranslateTransform();
            img.RenderTransform = ft;
            Loop(ft, TranslateTransform.YProperty, -9, 9, 3.2);
            moon.Children.Add(img);
        }
        hero.Children.Add(moon);
        stack.Children.Add(hero);

        // Números
        var stats = new UniformGrid { Columns = 4, Margin = new Thickness(0, 6, 0, 0) };
        stats.Children.Add(StatCard("\uE8F1", "Versão escolhida", _statVersion));
        stats.Children.Add(StatCard("\uE896", "Versões baixadas", _statInstalled));
        stats.Children.Add(StatCard("\uE74C", "Mods instalados", _statMods));
        stats.Children.Add(StatCard("\uE950", "Memória do jogo", _statRam));
        stack.Children.Add(stats);

        // Dica
        var tip = Card(Txt(Tips[_rng.Next(Tips.Length)], 13.5, SoftC, null, true), 16, 14);
        tip.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(tip);

        return Scroll(stack);
    }

    private static UIElement StatCard(string glyph, string label, TextBlock value)
    {
        value.FontSize = 24;
        value.FontWeight = FontWeights.Bold;
        value.Foreground = Brushes.White;
        value.TextTrimming = TextTrimming.CharacterEllipsis;

        var s = new StackPanel();
        s.Children.Add(new TextBlock { Text = glyph, FontFamily = Mdl, FontSize = 20, Foreground = B(Pink), Margin = new Thickness(0, 0, 0, 8) });
        s.Children.Add(value);
        s.Children.Add(Txt(label, 11.5, MutedC));
        var card = Card(s, 16, 16);
        var wrap = new Border { Child = card, Margin = new Thickness(0, 0, 12, 0) };
        HoverLift(card, 1.04);
        return wrap;
    }

    private void RefreshHome()
    {
        var hour = DateTime.Now.Hour;
        var hi = hour < 5 ? "Boa madrugada" : hour < 12 ? "Bom dia" : hour < 18 ? "Boa tarde" : "Boa noite";
        var acc = _main.LiteActiveAccount;
        _homeGreeting.Text = acc == null ? hi + "! 🌙" : $"{hi}, {acc.Name}! 🌙";

        var ver = _main.LiteSelectedVersion ?? "—";
        _homeChips.Text = $"{MainWindow.LiteLoaderTitle(_main.LiteLoader)}   ·   Minecraft {ver}";
        _statVersion.Text = ver;
        _statInstalled.Text = _main.BeautyInstalledCount.ToString();
        _statMods.Text = _main.BeautyModsCount().ToString();
        _statRam.Text = $"{_main.LiteRam} MB";
    }

    // =====================================================================
    //  Aba Jogar
    // =====================================================================

    private ProgressBar MakeBar()
    {
        var bar = new ProgressBar
        {
            Style = LiteWindow.ParseStyle(LiteWindow.BarXaml),
            Height = 5,
            Visibility = Visibility.Hidden
        };
        _bars.Add(bar);
        return bar;
    }

    private TextBlock MakeStatus()
    {
        var t = new TextBlock
        {
            Foreground = B(SoftC),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
            MinHeight = 16
        };
        _statuses.Add(t);
        return t;
    }

    private FrameworkElement BuildPlay()
    {
        var root = new Grid();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // ---- Formulário ----
        var form = new StackPanel();
        form.Children.Add(FieldLabel("CONTA"));
        StyleCombo(_accountBox, "Conta");
        _accountBox.SelectionChanged += (_, _) =>
        {
            if (_updating) return;
            if ((_accountBox.SelectedItem as LiteItem)?.Value is Account a)
            {
                _main.LiteSelectAccount(a);
                RefreshAccounts();
            }
        };
        form.Children.Add(_accountBox);

        var row = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var modeCol = new StackPanel();
        modeCol.Children.Add(FieldLabel("MODO"));
        StyleCombo(_loaderBox, "Modo (Vanilla, Fabric, Forge…)");
        _loaderBox.ItemsSource = Enum.GetValues<Loader>().Select(l => new LiteItem(MainWindow.LiteLoaderTitle(l), l)).ToList();
        _loaderBox.SelectionChanged += (_, _) =>
        {
            if (_updating) return;
            if ((_loaderBox.SelectedItem as LiteItem)?.Value is Loader l) _main.LiteSetLoader(l);
        };
        modeCol.Children.Add(_loaderBox);
        row.Children.Add(modeCol);
        var verCol = new StackPanel();
        verCol.Children.Add(FieldLabel("VERSÃO"));
        StyleCombo(_versionBox, "Versão do Minecraft (✔ = já baixada)");
        _versionBox.SelectionChanged += (_, _) =>
        {
            if (_updating) return;
            if ((_versionBox.SelectedItem as LiteItem)?.Value is string v)
            {
                _main.LiteSelectVersion(v);
                RefreshPlayInfo();
            }
        };
        verCol.Children.Add(_versionBox);
        Grid.SetColumn(verCol, 2);
        row.Children.Add(verCol);
        form.Children.Add(row);

        var check = LiteWindow.ParseStyle(LiteWindow.CheckXaml);
        _onlyInstalled.Style = check;
        _onlyInstalled.Content = "Só versões baixadas";
        _onlyInstalled.Margin = new Thickness(1, 16, 0, 0);
        _onlyInstalled.Click += (_, _) => RefreshVersions();
        form.Children.Add(_onlyInstalled);
        _hideOnPlay.Style = check;
        _hideOnPlay.Content = "Esconder o launcher ao jogar";
        _hideOnPlay.Margin = new Thickness(1, 10, 0, 0);
        _hideOnPlay.IsChecked = true;
        form.Children.Add(_hideOnPlay);

        form.Children.Add(FieldLabel("MEMÓRIA RAM", 18));
        _ramSlider = new Slider
        {
            Minimum = 1024,
            Maximum = Math.Max(2048, _main.LiteMaxRam),
            TickFrequency = 512,
            IsSnapToTickEnabled = true,
            Value = Math.Clamp(_main.LiteRam, 1024, Math.Max(2048, _main.LiteMaxRam)),
            Foreground = B(Pink)
        };
        _ramSlider.ValueChanged += (_, e) =>
        {
            _ramLabel.Text = $"{(int)e.NewValue} MB";
            if (!_updating) _main.LiteSetRam((int)e.NewValue);
        };
        _ramLabel.Text = $"{(int)_ramSlider.Value} MB";
        _ramLabel.Foreground = B(SoftC);
        _ramLabel.FontSize = 12.5;
        form.Children.Add(_ramSlider);
        form.Children.Add(_ramLabel);

        var play = new Button
        {
            Content = "JOGAR  ▶",
            Height = 54,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 22, 0, 0),
            Style = LiteWindow.AccentButton("16", "24")
        };
        play.Click += (_, _) => DoPlay();
        _playButtons.Add(play);
        form.Children.Add(play);

        var bar = MakeBar();
        bar.Margin = new Thickness(0, 14, 0, 0);
        form.Children.Add(bar);
        form.Children.Add(MakeStatus());

        var left = Card(form, 24, 20);
        left.VerticalAlignment = VerticalAlignment.Top;

        // ---- Painel de informações ----
        var info = new StackPanel();
        info.Children.Add(FieldLabel("VOCÊ VAI JOGAR"));
        _playVersionBig.FontSize = 46;
        _playVersionBig.FontWeight = FontWeights.Bold;
        _playVersionBig.Foreground = Brushes.White;
        info.Children.Add(_playVersionBig);
        var loaderName = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = B(Pink), Margin = new Thickness(2, 2, 0, 10), Name = "LoaderName" };
        info.Children.Add(loaderName);
        _playLoaderDesc.FontSize = 13.5;
        _playLoaderDesc.Foreground = B(SoftC);
        _playLoaderDesc.TextWrapping = TextWrapping.Wrap;
        _playLoaderDesc.Tag = loaderName;
        info.Children.Add(_playLoaderDesc);

        var right = Card(info, 24, 20);
        right.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(right, 2);

        root.Children.Add(Header("Jogar", "Escolha a conta, o modo e a versão, e é só abrir."));
        // O cabeçalho ocupa a linha de cima, os cartões ficam embaixo.
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(root.Children[0], 0);
        Grid.SetColumnSpan(root.Children[0], 3);
        Grid.SetRow(left, 1);
        Grid.SetRow(right, 1);
        root.Children.Add(left);
        root.Children.Add(right);
        return Scroll(root);
    }

    private void RefreshPlayInfo()
    {
        _playVersionBig.Text = _main.LiteSelectedVersion ?? "—";
        if (_playLoaderDesc.Tag is TextBlock name)
            name.Text = MainWindow.LiteLoaderTitle(_main.LiteLoader);
        _playLoaderDesc.Text = MainWindow.BeautyLoaderDesc(_main.LiteLoader);
    }

    private void DoPlay()
    {
        if (_main.LiteBusy) return;

        if (_main.LiteActiveAccount == null)
        {
            LiteDialogs.Message(this, "Escolha uma conta",
                "Para jogar você precisa de uma conta. Crie uma conta Moonlight (só o nome) ou entre com a conta Microsoft.",
                null, new[] { ("Ok", "ok") });
            OpenAccounts();
            if (_main.LiteActiveAccount == null) return;
        }

        if ((_versionBox.SelectedItem as LiteItem)?.Value is string v) _main.LiteSelectVersion(v);
        else if (_main.LiteSelectedVersion == null) return;

        SetPlayState(true);
        _main.LitePlay();
        Tick();
    }

    private void SetPlayState(bool busy)
    {
        foreach (var b in _playButtons)
        {
            b.IsEnabled = !busy && _main.LiteVersions.Count > 0;
            b.Content = busy ? "AGUARDE…" : "JOGAR  ▶";
        }
    }

    private void Tick()
    {
        var busy = _main.LiteBusy;

        var text = _main.LiteStatus;
        if (text != _lastStatus)
        {
            _lastStatus = text;
            foreach (var s in _statuses) s.Text = text;
        }

        foreach (var bar in _bars)
        {
            if (busy)
            {
                bar.Visibility = Visibility.Visible;
                var (indeterminate, max, value) = _main.LiteProgress;
                bar.IsIndeterminate = indeterminate;
                if (!indeterminate)
                {
                    bar.Maximum = Math.Max(max, 1);
                    bar.Value = value;
                }
            }
            else if (bar.Visibility != Visibility.Hidden)
            {
                bar.IsIndeterminate = false;
                bar.Visibility = Visibility.Hidden;
            }
        }

        if (busy != _wasBusy)
        {
            _wasBusy = busy;
            SetPlayState(busy);
            if (!busy) RefreshVersions(); // a versão que acabou de baixar já ganha o ✔
        }
    }

    // =====================================================================
    //  Contas e listas (chamadas pela MainWindow)
    // =====================================================================

    internal void OpenAccounts() => LiteDialogs.Accounts(this, _main, RefreshAccounts);

    internal void RefreshAccounts()
    {
        _updating = true;
        try
        {
            var items = _main.LiteAccounts.Select(a => new LiteItem($"{a.Name}   ·   {a.TypeLabel}", a)).ToList();
            var active = _main.LiteActiveAccount;
            if (items.Count == 0)
            {
                _accountBox.ItemsSource = new[] { new LiteItem("Nenhuma conta: clique na sua conta, no menu", null) };
                _accountBox.SelectedIndex = 0;
            }
            else
            {
                _accountBox.ItemsSource = items;
                _accountBox.SelectedItem = items.FirstOrDefault(i => ((Account)i.Value!).Key == active?.Key);
            }

            _chipName.Text = active?.Name ?? "Sem conta";
            _chipType.Text = active?.TypeLabel ?? "toque para entrar";
            _chipInitial.Text = string.IsNullOrEmpty(active?.Name) ? "?" : active!.Name.Substring(0, 1).ToUpperInvariant();
        }
        finally { _updating = false; }

        RefreshHome();
    }

    internal void RefreshVersions()
    {
        _updating = true;
        try
        {
            var cur = _main.LiteLoader;
            _loaderBox.SelectedItem = _loaderBox.Items.OfType<LiteItem>().FirstOrDefault(i => i.Value is Loader l && l == cur);

            var wanted = (_versionBox.SelectedItem as LiteItem)?.Value as string ?? _main.LiteSelectedVersion;
            IEnumerable<string> all = _main.LiteVersions;
            if (_onlyInstalled.IsChecked == true) all = all.Where(_main.LiteIsInstalled);

            var items = all.Select(v => new LiteItem(_main.LiteIsInstalled(v) ? v + "   ✔" : v, v)).ToList();
            _versionBox.ItemsSource = items;
            _versionBox.SelectedItem = items.FirstOrDefault(i => (string?)i.Value == wanted) ?? items.FirstOrDefault();
        }
        finally { _updating = false; }

        if ((_versionBox.SelectedItem as LiteItem)?.Value is string v2) _main.LiteSelectVersion(v2);
        SetPlayState(_main.LiteBusy);
        RefreshPlayInfo();
        RefreshHome();
        if (_verWrap != null) RefreshVersionsPage();
    }

    // =====================================================================
    //  Aba Versões
    // =====================================================================

    private FrameworkElement BuildVersions()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        root.Children.Add(Header("Versões", "Toque numa versão para escolher. Duas vezes para ir direto ao Jogar."));

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        var search = Field(out var tb, "Buscar versão (ex.: 1.20)", 260);
        _verSearch = tb;
        tb.TextChanged += (_, _) => RefreshVersionsPage();
        bar.Children.Add(search);
        var seg = Segmented(new[] { "Todas", "Baixadas ✔" }, 0, 118, i =>
        {
            _verOnlyInstalled = i == 1;
            RefreshVersionsPage();
        });
        seg.Root.Margin = new Thickness(12, 0, 0, 0);
        bar.Children.Add(seg.Root);
        _verCount = Txt("", 12, MutedC);
        _verCount.VerticalAlignment = VerticalAlignment.Center;
        _verCount.Margin = new Thickness(16, 0, 0, 0);
        bar.Children.Add(_verCount);
        Grid.SetRow(bar, 1);
        root.Children.Add(bar);

        _verWrap = new WrapPanel();
        var sv = Scroll(_verWrap);
        Grid.SetRow(sv, 2);
        root.Children.Add(sv);
        return root;
    }

    private void RefreshVersionsPage()
    {
        if (_verWrap == null) return;

        var q = _verSearch?.Text.Trim() ?? "";
        IEnumerable<string> list = _main.LiteVersions;
        if (_verOnlyInstalled) list = list.Where(_main.LiteIsInstalled);
        if (q.Length > 0) list = list.Where(v => v.Contains(q, StringComparison.OrdinalIgnoreCase));
        var all = list.ToList();
        var shown = all.Take(150).ToList();

        var sig = $"{_main.LiteLoader}|{q}|{_verOnlyInstalled}|{_main.BeautyInstalledCount}|{shown.Count}|{(shown.Count > 0 ? shown[0] : "")}";
        if (_verCount != null)
            _verCount.Text = all.Count > shown.Count ? $"Mostrando {shown.Count} de {all.Count} (use a busca)" : $"{all.Count} versões";

        if (sig == _verSig)
        {
            UpdateVersionSelection();
            return;
        }
        _verSig = sig;
        _verWrap.Children.Clear();
        _verCards.Clear();

        var i = 0;
        foreach (var v in shown)
        {
            var version = v;
            var installed = _main.LiteIsInstalled(v);
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Txt(v, 21, "#FFFFFF", FontWeights.Bold));
            s.Children.Add(Txt(installed ? "✔ Baixada" : "☁ Online", 11.5, installed ? "#86EFAC" : MutedC));
            var card = new Border
            {
                Width = 150,
                Height = 84,
                CornerRadius = new CornerRadius(16),
                BorderThickness = new Thickness(1.5),
                Padding = new Thickness(16, 0, 10, 0),
                Cursor = Cursors.Hand,
                Child = s
            };
            card.MouseLeftButtonUp += (_, e) =>
            {
                _main.LiteSelectVersion(version);
                if (e.ClickCount >= 2) Navigate(1);
                RefreshVersions();
            };
            HoverLift(card);
            _verCards[v] = card;
            var wrap = new Border { Child = card, Margin = new Thickness(0, 0, 12, 12) };
            _verWrap.Children.Add(wrap);
            Reveal(wrap, Math.Min(i++, 24) * 22, 14);
        }
        UpdateVersionSelection();
    }

    private void UpdateVersionSelection()
    {
        var sel = _main.LiteSelectedVersion;
        foreach (var (v, card) in _verCards)
        {
            var on = v == sel;
            card.BorderBrush = on ? B(Pink) : B("#33FFFFFF");
            card.Background = on
                ? new LinearGradientBrush(Color.FromArgb(0x66, 0xF0, 0x60, 0x9E), Color.FromArgb(0x50, 0x9B, 0x5C, 0xF0), 45)
                : new LinearGradientBrush(Color.FromArgb(0xC8, 0x1B, 0x1D, 0x3C), Color.FromArgb(0xB4, 0x11, 0x13, 0x29), 90);
        }
    }

    // =====================================================================
    //  Aba Mods (legendas em inglês ⇄ português; nomes nunca mudam)
    // =====================================================================

    private FrameworkElement BuildMods()
    {
        var root = new Grid();
        for (var i = 0; i < 3; i++) root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var head = Header("Mods", "Mods, modpacks, texturas e shaders do Modrinth e do CurseForge.");
        root.Children.Add(head);

        // Linha 1: tipo, fonte e idioma das legendas
        var row1 = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var types = new[] { "mod", "modpack", "resourcepack", "shader" };
        var typeSeg = Segmented(new[] { "🧩 Mods", "📦 Modpacks", "🎨 Texturas", "✨ Shaders" }, 0, 118, i =>
        {
            _modsType = types[i];
            if (_modsLoaderBox != null) _modsLoaderBox.Visibility = _modsType == "mod" ? Visibility.Visible : Visibility.Collapsed;
            _modsPage = 0;
            _ = SearchModsAsync();
        });
        typeSeg.Root.Margin = new Thickness(0, 0, 12, 8);
        row1.Children.Add(typeSeg.Root);

        var sourceSeg = Segmented(new[] { "Modrinth", "CurseForge" }, 0, 110, i =>
        {
            _modsSource = i == 0 ? "Modrinth" : "CurseForge";
            _modsPage = 0;
            _ = SearchModsAsync();
        });
        sourceSeg.Root.Margin = new Thickness(0, 0, 12, 8);
        row1.Children.Add(sourceSeg.Root);

        var langSeg = Segmented(new[] { "🇧🇷 Português", "🇺🇸 English" }, _ptOn ? 0 : 1, 118, i =>
        {
            _ptOn = i == 0;
            _main.BeautyPt = _ptOn;
            ApplyDescLanguage();
        });
        langSeg.Root.ToolTip = "Idioma das legendas (descrições). Os nomes dos mods nunca são traduzidos.";
        langSeg.Root.Margin = new Thickness(0, 0, 0, 8);
        row1.Children.Add(langSeg.Root);
        Grid.SetRow(row1, 1);
        root.Children.Add(row1);

        // Linha 2: busca, versão do Minecraft e loader
        var row2 = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        var search = Field(out var q, "Buscar mods (ex.: sodium, minimapa…)", 300);
        _modsQuery = q;
        search.Margin = new Thickness(0, 0, 10, 6);
        q.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { _modsPage = 0; _ = SearchModsAsync(); }
        };
        row2.Children.Add(search);

        var mc = Field(out var mcBox, "Versão (ex.: 1.20.1)", 150);
        _modsMc = mcBox;
        mc.Margin = new Thickness(0, 0, 10, 6);
        mcBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { _modsPage = 0; _ = SearchModsAsync(); }
        };
        row2.Children.Add(mc);

        var loaderSeg = Segmented(new[] { "Fabric", "Forge", "NeoForge", "Quilt" }, 0, 88, i =>
        {
            _modsLoader = ModLoaders[i];
            _modsPage = 0;
            _ = SearchModsAsync();
        });
        loaderSeg.Root.Margin = new Thickness(0, 0, 10, 6);
        _modsLoaderBox = loaderSeg.Root;
        _loaderSeg = loaderSeg;
        row2.Children.Add(loaderSeg.Root);

        var go = new Button
        {
            Content = "🔎  Buscar",
            Width = 120,
            Height = 38,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 6),
            Style = LiteWindow.AccentButton("11", "14")
        };
        go.Click += (_, _) => { _modsPage = 0; _ = SearchModsAsync(); };
        row2.Children.Add(go);
        Grid.SetRow(row2, 2);
        root.Children.Add(row2);

        // Resultados
        _modsWrap = new WrapPanel();
        _modsScroll = Scroll(_modsWrap);
        Grid.SetRow(_modsScroll, 3);
        root.Children.Add(_modsScroll);

        // Rodapé: página e mensagem
        var foot = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _modsStatus = Txt("", 12.5, SoftC);
        _modsStatus.VerticalAlignment = VerticalAlignment.Center;
        _modsStatus.TextTrimming = TextTrimming.CharacterEllipsis;
        foot.Children.Add(_modsStatus);

        var pager = new StackPanel { Orientation = Orientation.Horizontal };
        _modsPrev = new Button { Content = "‹", Width = 38, Height = 34, FontSize = 18, Style = LiteWindow.GlassButton("10") };
        _modsNext = new Button { Content = "›", Width = 38, Height = 34, FontSize = 18, Style = LiteWindow.GlassButton("10") };
        _modsPrev.Click += (_, _) => { if (_modsPage > 0) { _modsPage--; _ = SearchModsAsync(); } };
        _modsNext.Click += (_, _) => { _modsPage++; _ = SearchModsAsync(); };
        _modsPageText = Txt("", 12.5, SoftC);
        _modsPageText.VerticalAlignment = VerticalAlignment.Center;
        _modsPageText.Margin = new Thickness(12, 0, 12, 0);
        pager.Children.Add(_modsPrev);
        pager.Children.Add(_modsPageText);
        pager.Children.Add(_modsNext);
        Grid.SetColumn(pager, 1);
        foot.Children.Add(pager);
        Grid.SetRow(foot, 4);
        root.Children.Add(foot);

        return root;
    }

    private void OnModsShown()
    {
        if (_modsMc == null) return;

        // Acompanha a versão e o modo escolhidos na aba Jogar, mas só quando eles mudam.
        var mc = _main.BeautyMcVersion();
        var changed = false;
        if (mc.Length > 0 && mc != _modsSyncedMc)
        {
            _modsMc.Text = mc;
            _modsSyncedMc = mc;
            changed = true;
        }

        if (changed || _modsFirst)
        {
            _modsFirst = false;
            _modsLoader = _main.BeautyModsLoader();
            var li = Array.IndexOf(ModLoaders, _modsLoader);
            if (li >= 0) _loaderSeg?.Select(li);
            _modsPage = 0;
            _ = SearchModsAsync();
        }
    }

    private async Task SearchModsAsync()
    {
        if (_modsWrap == null || _modsQuery == null || _modsMc == null) return;

        var id = ++_modsSearchId;
        var query = _modsQuery.Text.Trim();
        var mc = _modsMc.Text.Trim();
        var type = _modsType;
        var source = _modsSource;
        var loader = _modsLoader;
        var page = _modsPage;

        _trCts.Cancel();
        _trCts = new CancellationTokenSource();

        if (_modsStatus != null) _modsStatus.Text = "Buscando…";
        _modsWrap.Opacity = 0.35;

        try
        {
            List<ContentItem> items;
            int total;
            if (source == "Modrinth")
                (items, total) = await ContentApi.SearchModrinthAsync(query, type, mc, loader, Array.Empty<string>(), page);
            else
                (items, total) = await ContentApi.SearchCurseForgeAsync(_main.BeautyCurseKey, query, type, mc, loader, Array.Empty<int>(), page);

            if (id != _modsSearchId) return; // chegou uma busca mais nova

            _modsTotal = total;
            ShowModCards(items);
            _modsWrap.Opacity = 1;
            if (_modsStatus != null)
                _modsStatus.Text = items.Count == 0 ? "Nada encontrado. Tente outra palavra ou outra versão." : $"{total} resultados · {source}";
            UpdatePager();
        }
        catch (Exception ex)
        {
            if (id != _modsSearchId) return;
            _modsWrap.Opacity = 1;
            if (ex is not HttpRequestException) LauncherLog.Write("Erro na busca de mods (modo Beautiful)", ex);
            if (_modsStatus != null)
                _modsStatus.Text = ex is HttpRequestException
                    ? "Não consegui falar com o site. Verifique sua internet."
                    : "Erro: " + ex.Message;
        }
    }

    private void UpdatePager()
    {
        var pages = Math.Max(1, (int)Math.Ceiling(_modsTotal / (double)ContentApi.PageSize));
        if (_modsPageText != null) _modsPageText.Text = $"Página {_modsPage + 1} de {pages}";
        if (_modsPrev != null) _modsPrev.IsEnabled = _modsPage > 0;
        if (_modsNext != null) _modsNext.IsEnabled = _modsPage + 1 < pages;
    }

    private void ShowModCards(List<ContentItem> items)
    {
        if (_modsWrap == null) return;
        _modsWrap.Children.Clear();
        _modCards.Clear();
        _modsScroll?.ScrollToTop();

        var i = 0;
        foreach (var item in items)
        {
            var card = BuildModCard(item, out var desc, out var badge);
            _modCards.Add((item, desc, badge));
            var wrap = new Border { Child = card, Margin = new Thickness(0, 0, 14, 14) };
            _modsWrap.Children.Add(wrap);
            Reveal(wrap, Math.Min(i++, 14) * 40, 16);
        }
        ApplyDescLanguage();
    }

    private UIElement BuildModCard(ContentItem item, out TextBlock desc, out TextBlock badge)
    {
        // Ícone
        var iconHolder = new Border
        {
            Width = 58,
            Height = 58,
            CornerRadius = new CornerRadius(14),
            Background = B("#26FFFFFF"),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 14, 0),
            ClipToBounds = true,
            Child = new TextBlock
            {
                Text = "🧩",
                FontSize = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        if (item.IconUrl.StartsWith("http"))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(item.IconUrl);
                bmp.DecodePixelWidth = 116;
                bmp.EndInit(); // sem OnLoad: a foto baixa em segundo plano e não trava a tela
                bmp.DownloadFailed += (_, _) => iconHolder.Child = new TextBlock
                {
                    Text = "🧩",
                    FontSize = 24,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var img = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                iconHolder.Child = img;
            }
            catch { /* sem ícone: fica o emoji */ }
        }

        // Textos. O NOME fica sempre como veio do site.
        var title = Txt(item.Title, 16, "#FFFFFF", FontWeights.Bold);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.ToolTip = item.Title;

        var meta = Txt($"por {item.Author}   ·   ⬇ {item.DownloadsText}", 11.5, MutedC);
        meta.TextTrimming = TextTrimming.CharacterEllipsis;

        desc = new TextBlock
        {
            Text = item.Description,
            FontSize = 12.5,
            Foreground = B(SoftC),
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            LineHeight = 17,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            MaxHeight = 52,
            Margin = new Thickness(0, 8, 0, 0)
        };

        badge = new TextBlock
        {
            Text = "🌐 traduzido",
            FontSize = 10.5,
            Foreground = B("#86EFAC"),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };

        var action = new Button
        {
            Content = item.Type == "modpack" ? "🌐  Abrir página" : "⬇  Instalar",
            Height = 32,
            Padding = new Thickness(14, 0, 14, 0),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Style = LiteWindow.AccentButton("10", "10"),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        action.Click += async (_, _) =>
        {
            action.IsEnabled = false;
            var old = action.Content;
            action.Content = "Instalando…";
            var msg = await _main.BeautyInstallAsync(item, _modsMc?.Text.Trim() ?? "", _modsLoader);
            if (_modsStatus != null) _modsStatus.Text = msg;
            action.Content = msg.StartsWith("✔") ? "✔  Pronto" : old;
            action.IsEnabled = true;
        };

        var foot = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.Children.Add(badge);
        Grid.SetColumn(action, 1);
        foot.Children.Add(action);

        var text = new StackPanel();
        text.Children.Add(title);
        text.Children.Add(meta);
        text.Children.Add(desc);
        text.Children.Add(foot);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(iconHolder);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var card = Card(grid, 16, 18);
        card.Width = 372;
        HoverLift(card, 1.025);

        // Clicar no cartão (fora do botão Instalar) abre a janela com mais informações do mod.
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject src && ModDetailsWindow.InsideButton(src)) return;
            e.Handled = true;
            var win = new ModDetailsWindow(item, _main.BeautyCfKey(), _main.BeautyOpenUrl, async i =>
            {
                var msg = await _main.BeautyInstallAsync(i, _modsMc?.Text.Trim() ?? "", _modsLoader);
                if (_modsStatus != null) _modsStatus.Text = msg;
            });
            win.Owner = this;
            win.ShowDialog();
        };
        return card;
    }

    // Põe todas as legendas na tela no idioma escolhido. Só a descrição muda: título, autor e números ficam como estão.
    private void ApplyDescLanguage()
    {
        _trCts.Cancel();
        _trCts = new CancellationTokenSource();
        var ct = _trCts.Token;
        var searchId = _modsSearchId;

        foreach (var (item, desc, badge) in _modCards)
        {
            if (!_ptOn)
            {
                SwapText(desc, item.Description);
                desc.ToolTip = null;
                badge.Visibility = Visibility.Collapsed;
                continue;
            }

            if (string.IsNullOrWhiteSpace(item.Description)) continue;

            if (Translator.TryCached(item.Description, item.Title, out var cached))
            {
                SwapText(desc, cached);
                desc.ToolTip = "Original: " + item.Description;
                badge.Visibility = cached == item.Description ? Visibility.Collapsed : Visibility.Visible;
            }
            else
            {
                badge.Text = "🌐 traduzindo…";
                badge.Foreground = B(MutedC);
                badge.Visibility = Visibility.Visible;
                _ = TranslateCardAsync(item, desc, badge, ct, searchId);
            }
        }
    }

    private async Task TranslateCardAsync(ContentItem item, TextBlock desc, TextBlock badge, CancellationToken ct, int searchId)
    {
        try
        {
            var pt = await Translator.ToPortugueseAsync(item.Description, item.Title, ct);
            if (ct.IsCancellationRequested || searchId != _modsSearchId || !_ptOn) return;

            if (pt == null)
            {
                badge.Text = "sem tradução (sem internet?)";
                return;
            }

            SwapText(desc, pt);
            desc.ToolTip = "Original: " + item.Description;
            badge.Text = "🌐 traduzido";
            badge.Foreground = B("#86EFAC");
            badge.Visibility = pt == item.Description ? Visibility.Collapsed : Visibility.Visible;
        }
        catch (OperationCanceledException) { /* busca nova ou idioma trocado */ }
        catch (Exception ex)
        {
            LauncherLog.Write("Tradução da legenda falhou", ex);
        }
    }

    // Troca o texto com um desvanecer rápido (some, troca, volta).
    private static void SwapText(TextBlock t, string text)
    {
        if (t.Text == text) return;
        var fade = new DoubleAnimation(1, 0.15, TimeSpan.FromMilliseconds(140));
        fade.Completed += (_, _) =>
        {
            t.Text = text;
            t.BeginAnimation(OpacityProperty, new DoubleAnimation(0.15, 1, TimeSpan.FromMilliseconds(260)));
        };
        t.BeginAnimation(OpacityProperty, fade);
    }

    // =====================================================================
    //  Aba Ajustes
    // =====================================================================

    private FrameworkElement BuildSettings()
    {
        var stack = new StackPanel();
        stack.Children.Add(Header("Ajustes", "Modo do launcher, efeitos e atalhos úteis."));

        // Modo
        var modes = new[] { "Auto", "Full", "Light", "Beautiful" };
        var cur = Array.IndexOf(modes, Perf.Setting);
        var modeBox = new StackPanel();
        modeBox.Children.Add(Txt("Modo do launcher", 17, "#FFFFFF", FontWeights.Bold));
        var hint = Txt("Automático liga o visual leve em PCs fracos. Completo é a interface original. Leve é a janelinha simples. Beautiful é esta.", 12.5, MutedC, null, true);
        hint.Margin = new Thickness(0, 4, 0, 12);
        modeBox.Children.Add(hint);
        var seg = Segmented(new[] { "🤖 Automático", "✨ Completo", "🍃 Leve", "🌸 Beautiful" }, cur < 0 ? 3 : cur, 128, i =>
        {
            // Pode fechar esta janela (troca de modo): nada vem depois.
            _main.LiteSetPerfMode(modes[i]);
        });
        modeBox.Children.Add(seg.Root);
        stack.Children.Add(Card(modeBox, 22, 18));

        // Efeitos e legendas
        var check = LiteWindow.ParseStyle(LiteWindow.CheckXaml);
        var fxBox = new StackPanel();
        fxBox.Children.Add(Txt("Efeitos e idioma", 17, "#FFFFFF", FontWeights.Bold));
        var fx = new CheckBox { Style = check, Content = "Estrelas, brilhos e estrelas cadentes no fundo", IsChecked = _fx, Margin = new Thickness(1, 14, 0, 0) };
        fx.Click += (_, _) =>
        {
            _main.BeautyFx = fx.IsChecked == true;
            SetFx(fx.IsChecked == true);
        };
        fxBox.Children.Add(fx);
        var pt = new CheckBox { Style = check, Content = "Traduzir as legendas dos mods para português (os nomes nunca mudam)", IsChecked = _ptOn, Margin = new Thickness(1, 12, 0, 0) };
        pt.Click += (_, _) =>
        {
            _ptOn = pt.IsChecked == true;
            _main.BeautyPt = _ptOn;
            ApplyDescLanguage();
        };
        fxBox.Children.Add(pt);
        var fxCard = Card(fxBox, 22, 18);
        fxCard.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(fxCard);

        // Atalhos
        var tools = new StackPanel();
        tools.Children.Add(Txt("Atalhos", 17, "#FFFFFF", FontWeights.Bold));
        var mem = Txt($"Memória usada pelo launcher: {Perf.WorkingSetMb} MB", 12.5, MutedC);
        mem.Margin = new Thickness(0, 4, 0, 12);
        tools.Children.Add(mem);
        var row = new WrapPanel();
        Button Tool(string text, Action act)
        {
            var b = new Button { Content = text, Height = 38, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(0, 0, 10, 10), Style = LiteWindow.GlassButton("11") };
            b.Click += (_, _) => act();
            return b;
        }
        row.Children.Add(Tool("🧹  Liberar memória", () =>
        {
            var before = Perf.WorkingSetMb;
            _main.BeautyFreeMemory();
            mem.Text = $"Memória usada pelo launcher: {Perf.WorkingSetMb} MB (antes: {before} MB)";
        }));
        row.Children.Add(Tool("📁  Pasta do jogo", () => _main.LiteOpenFolder("")));
        row.Children.Add(Tool("📦  Pasta de mods", () => _main.LiteOpenFolder("mods")));
        row.Children.Add(Tool("📜  Log do launcher", _main.LiteOpenLog));
        row.Children.Add(Tool("🖼  Logo da abertura", () => _main.OpenLogoPicker(this)));
        tools.Children.Add(row);
        var toolCard = Card(tools, 22, 18);
        toolCard.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(toolCard);

        return Scroll(stack);
    }

    // =====================================================================
    //  Jogo aberto / fechado
    // =====================================================================

    internal void OnGameStarted()
    {
        if (_hideOnPlay.IsChecked != true)
        {
            WindowState = WindowState.Minimized;
            return;
        }

        // Some com um desvanecer suave e depois se esconde.
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(420));
        fade.Completed += (_, _) =>
        {
            Hide();
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
        };
        BeginAnimation(OpacityProperty, fade);
    }

    internal void Reappear()
    {
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(520))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        Tick();
        RefreshHome();
    }

    internal string ShowMessage(string title, string message, string? details, (string Label, string Key)[] buttons) =>
        LiteDialogs.Message(this, title, message, details, buttons);
}
