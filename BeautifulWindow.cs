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
using ShapePath = System.Windows.Shapes.Path;

namespace MoonlightLauncher;

/// <summary>
/// Modo BEAUTIFUL: interface nova, bonita e cheia de detalhes. Céu com estrelas que piscam, estrelas cadentes e brilhos
/// lentos ao fundo; menu lateral com uma "pílula" que desliza até a aba escolhida; troca de abas com animação
/// (a página sai deslizando e a nova entra com fade, deslize e zoom suave); cartões que aparecem em sequência.
/// Abas: Início, Jogar, Versões, Mods (legendas em inglês ⇄ português, sem mexer nos nomes) e Ajustes.
/// Como o modo Leve, esta janela só mostra e pede: contas, versões e o jogo continuam na MainWindow (escondida).
/// </summary>
public sealed partial class BeautifulWindow : Window
{
    private readonly MainWindow _main;

    // ---------- Cores ----------
    private static string Pink => BeautyTheme.Hi;
    private static string Violet => BeautyTheme.A2;
    private const string TextC = "#F2F4FF";
    private const string MutedC = "#9AA0C8";
    private const string SoftC = "#C9CDE8";

    private static readonly FontFamily Mdl = new("Segoe MDL2 Assets");

    private static SolidColorBrush B(string hex) => LiteWindow.Rgb(hex);

    // ---------- Fundo animado ----------
    private readonly Canvas _bg = new() { IsHitTestVisible = false };
    private readonly List<(double X, double Y, double T, int L)> _starPts = new();
    private ShapePath? _starFar;
    private ShapePath? _starA;
    private ShapePath? _starB;
    private double _starW, _starH;
    private bool _hasSky;       // o fundo escolhido tem céu (estrelas e luzes)
    private readonly List<(IAnimatable Target, DependencyProperty Prop, AnimationTimeline Anim)> _loops = new();
    private readonly Random _rng = new();
    private readonly DispatcherTimer _shootTimer;
    private Ellipse? _orbA;
    private Ellipse? _orbB;
    private Ellipse? _orbC;
    private bool _fx = true;

    // ---------- Navegação ----------
    private sealed class NavItem
    {
        public string Title = "";
        public string Glyph = "";
        public string Tag = "";
        public string Tip = "";
        public Func<FrameworkElement> Build = null!;
        public FrameworkElement? Page;
        public Action? OnShow;
        public Action? OnHide;
        public Action<int, bool>? SelectSub;   // só nos grupos: abre uma das partes (posição, chamar OnShow?)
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
    private readonly List<RunnerBar> _runnerBars = new();   // barras com o boneco da skin correndo em cima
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
    private readonly TextBlock _homeLoader = new();
    private readonly TextBlock _homeMc = new();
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
    private readonly Dictionary<Loader, Border> _loaderChips = new();
    private TextBlock? _verBarText;
    private static readonly Dictionary<string, ImageBrush> VerArt = new();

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

    private int VisualTab => _nav.FindIndex(n => n.Tag == "Visual");
    private readonly int _startTab;
    private DispatcherTimer? _applyTimer;
    private static double _visualOffset;   // onde a aba Visual estava rolada (continua no mesmo lugar depois de aplicar)
    private TextBlock? _lookMsg;
    private ScrollViewer? _visualScroll;

    public BeautifulWindow(MainWindow main, int startTab = -1)
    {
        _main = main;
        _startTab = startTab;
        if (!BeautyTheme.Loaded) BeautyTheme.Load();
        _ptOn = main.BeautyPt;
        _fx = main.BeautyFx;

        Title = "Moonlight Launcher " + Updater.CurrentText + " [Beautiful]";
        Width = 1220;
        Height = 740;
        MinWidth = 1000;
        MinHeight = 640;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = B(BeautyTheme.Look.Bg1);
        Foreground = B(TextC);
        FontFamily = new FontFamily(BeautyTheme.Look.Font);
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        try
        {
            if (string.IsNullOrEmpty(main.SplashIconChoice))
                Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/icon.ico"));
            else
                Icon = LogoStore.Load(main.SplashIconChoice, 64);
        }
        catch { /* sem ícone: não é crítico */ }

        var root = new Grid();
        root.Children.Add(BuildBackground());

        var layout = new Grid();
        if (IsTop)
        {
            // Abas em cima: uma cápsula de vidro com o logo, os ícones e a conta.
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _sidebar = BuildTopBar();
            _sidebar.RenderTransform = _sideT;
            layout.Children.Add(_sidebar);

            _host.Margin = new Thickness(26, 6, 26, 22);
            Grid.SetRow(_host, 1);
            layout.Children.Add(_host);
        }
        else
        {
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(BeautyTheme.Look.Sidebar == "compact" ? 96 : 250) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _sidebar = BuildSidebar();
            _sidebar.RenderTransform = _sideT;
            layout.Children.Add(_sidebar);

            _host.Margin = new Thickness(8, 22, 26, 22);
            Grid.SetColumn(_host, 1);
            layout.Children.Add(_host);
        }
        var zoom = BeautyTheme.Look.Zoom / 100.0;
        if (Math.Abs(zoom - 1) > 0.001) layout.LayoutTransform = new ScaleTransform(zoom, zoom);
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
            Navigate(_startTab >= 0 && _startTab < _nav.Count ? _startTab : 0);
            if (_startTab < 0) PlayIntro();
        };
        IsVisibleChanged += (_, _) => { UpdateRunning(); DiscordVisibilityChanged(); };
        StateChanged += (_, _) => { UpdateRunning(); DiscordVisibilityChanged(); };
        PreviewKeyDown += OnKeys;
        Closed += (_, _) =>
        {
            _discordHost?.Hidden();   // fecha o navegador do Discord
            _timer.Stop();
            _shootTimer.Stop();
            _applyTimer?.Stop();
            _trCts.Cancel();
            Translator.Flush();
            _main.BeautyReleasePages(this);   // devolve à janela grande as telas emprestadas (Skins, Conversas…)
            if (!Switching) _main.Close(); // fechar a janela bonita fecha o launcher
        };
    }

    // =====================================================================
    //  Fundo
    // =====================================================================

    private UIElement BuildBackground()
    {
        var look = BeautyTheme.Look;
        var style = look.BgStyle;
        var g = new Grid { IsHitTestVisible = false };

        // Base: degradê escuro (ou cor lisa).
        g.Children.Add(new Border
        {
            Background = style == "plain"
                ? B(look.Bg1)
                : new LinearGradientBrush(new GradientStopCollection
                {
                    new GradientStop(BeautyTheme.C(look.Bg0), 0),
                    new GradientStop(BeautyTheme.C(look.Bg1), 0.55),
                    new GradientStop(BeautyTheme.C(look.Bg2), 1)
                }, 60)
        });

        // Imagem do jogador, escurecida para o texto continuar legível.
        if (style == "image")
        {
            var bmp = BeautyTheme.LoadBackgroundImage();
            if (bmp != null)
            {
                var pic = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
                g.Children.Add(pic);
                var dim = (byte)Math.Clamp(look.BgDim * 255 / 100, 0, 230);
                g.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(dim, 4, 5, 14)) });
            }
        }

        _hasSky = style is "stars" or "aurora" or "gradient";
        if (_hasSky)
        {
            var big = style == "aurora";
            var size = big ? 860.0 : style == "gradient" ? 700.0 : 620.0;
            var op = big ? 0.5 : style == "gradient" ? 0.3 : 0.34;

            _orbA = Orb(look.OrbA, size, op);
            _orbB = Orb(look.OrbB, size, op);
            _bg.Children.Add(_orbA);
            _bg.Children.Add(_orbB);
            Canvas.SetLeft(_orbA, -size * 0.29);
            Canvas.SetTop(_orbA, -size * 0.32);

            var ta = new TranslateTransform();
            var tb = new TranslateTransform();
            _orbA.RenderTransform = ta;
            _orbB.RenderTransform = tb;
            Loop(ta, TranslateTransform.XProperty, 0, 90, 16);
            Loop(ta, TranslateTransform.YProperty, 0, 60, 21);
            Loop(tb, TranslateTransform.XProperty, 0, -80, 19);
            Loop(tb, TranslateTransform.YProperty, 0, -50, 14);

            if (big)
            {
                _orbC = Orb(BeautyTheme.Mix(look.OrbA, look.OrbB, 0.5), size * 0.8, 0.4);
                var tc = new TranslateTransform();
                _orbC.RenderTransform = tc;
                _bg.Children.Add(_orbC);
                Loop(tc, TranslateTransform.XProperty, -120, 140, 23);
                Loop(tc, TranslateTransform.YProperty, -60, 80, 17);
            }

            if (style == "stars") BuildStarLayers();
        }

        _bg.SizeChanged += (_, _) => PlaceStars();
        g.Children.Add(_bg);

        // Véu que escurece as bordas, só para o texto ficar sempre legível.
        if (look.Vignette)
        {
            g.Children.Add(new Border
            {
                Background = new RadialGradientBrush(Color.FromArgb(0x00, 0, 0, 0), Color.FromArgb(0x70, 0, 0, 0))
                {
                    Center = new Point(0.5, 0.45),
                    RadiusX = 0.85,
                    RadiusY = 0.85
                }
            });
        }
        return g;
    }

    private static Ellipse Orb(string hex, double size, double opacity)
    {
        var c = BeautyTheme.C(hex);
        return new Ellipse
        {
            Width = size,
            Height = size,
            Opacity = opacity,
            Fill = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)),
            CacheMode = new BitmapCache() // a luz vira "figurinha": mexer só desliza a imagem pronta
        };
    }

    // Estrelas em 3 camadas (uma forma só cada): só 2 animações no total, em vez de uma por estrela.
    private void BuildStarLayers()
    {
        _starPts.Clear();
        var rnd = new Random(11);
        var total = Math.Clamp(BeautyTheme.Look.Stars, 0, 300);
        for (var i = 0; i < total; i++)
        {
            var roll = rnd.Next(10);
            _starPts.Add((rnd.NextDouble(), rnd.NextDouble(), rnd.NextDouble(), roll < 5 ? 0 : roll < 8 ? 1 : 2));
        }
        if (total == 0) return;

        var tint = BeautyTheme.Mix(BeautyTheme.A1, "#FFFFFF", 0.75);
        _starFar = new ShapePath { Fill = Brushes.White, Opacity = 0.45, IsHitTestVisible = false };
        _starA = new ShapePath { Fill = B(tint), Opacity = 0.9, IsHitTestVisible = false };
        _starB = new ShapePath { Fill = Brushes.White, Opacity = 0.9, IsHitTestVisible = false };
        _bg.Children.Add(_starFar);
        _bg.Children.Add(_starA);
        _bg.Children.Add(_starB);
        Loop(_starA, OpacityProperty, 0.25, 0.95, 2.8);
        Loop(_starB, OpacityProperty, 0.35, 1.0, 4.1, 1.1);
    }

    private Geometry StarGeometry(int layer, double w, double h)
    {
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var p in _starPts)
        {
            if (p.L != layer) continue;
            var r = layer == 0 ? 0.5 + p.T * 0.7 : layer == 1 ? 0.8 + p.T * 0.7 : 1.1 + p.T * 0.9;
            group.Children.Add(new EllipseGeometry(new Point(p.X * w, p.Y * h), r, r));
        }
        group.Freeze();
        return group;
    }

    private void PlaceStars()
    {
        var w = _bg.ActualWidth;
        var h = _bg.ActualHeight;
        if (w < 50 || h < 50) return;

        if (_orbB != null)
        {
            Canvas.SetLeft(_orbB, w - _orbB.Width * 0.68);
            Canvas.SetTop(_orbB, h - _orbB.Width * 0.61);
        }
        if (_orbC != null)
        {
            Canvas.SetLeft(_orbC, w * 0.5 - _orbC.Width / 2);
            Canvas.SetTop(_orbC, h * 0.5 - _orbC.Width / 2);
        }

        if (_starFar == null || _starA == null || _starB == null) return;
        if (Math.Abs(w - _starW) < 24 && Math.Abs(h - _starH) < 24) return; // quase do mesmo tamanho: não refaz
        _starW = w;
        _starH = h;
        _starFar.Data = StarGeometry(0, w, h);
        _starA.Data = StarGeometry(1, w, h);
        _starB.Data = StarGeometry(2, w, h);
    }

    // Anima uma propriedade em vai-e-volta para sempre; guarda a animação para poder pausar (janela escondida/minimizada).
    private void Loop(IAnimatable target, DependencyProperty prop, double from, double to, double seconds,
        double delay = 0, bool reverse = true)
    {
        var speed = Math.Max(0.25, BeautyTheme.Look.Speed);
        var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds / speed))
        {
            AutoReverse = reverse,
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = TimeSpan.FromSeconds(delay)
        };
        if (reverse) a.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
        if (!BeautyTheme.Look.Smooth) Timeline.SetDesiredFrameRate(a, 30); // fundo a 30 quadros: metade do trabalho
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
        if (running && _fx && _hasSky && BeautyTheme.Look.Shooting) _shootTimer.Start(); else _shootTimer.Stop();
        if (running) _timer.Start(); else _timer.Stop();

        foreach (var (target, prop, anim) in _loops)
            target.BeginAnimation(prop, running && _fx ? anim : null);
    }

    private void ShootingStar()
    {
        if (!_fx || !_hasSky || _bg.ActualWidth < 300) return;

        var tint = BeautyTheme.C(BeautyTheme.Sub);
        var star = new Rectangle
        {
            Width = 130,
            Height = 2,
            RadiusX = 1,
            RadiusY = 1,
            Opacity = 0,
            Fill = new LinearGradientBrush(Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0xE6, tint.R, tint.G, tint.B), 0)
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
        "<Border x:Name='Bd' Background='Transparent' CornerRadius='@CR'>" +
        "<ContentPresenter HorizontalAlignment='@HA' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/></Border>" +
        "<ControlTemplate.Triggers>" +
        "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#18FFFFFF'/></Trigger>" +
        "<Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Background' Value='#2AFFFFFF'/></Trigger>" +
        "<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>" +
        "</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";

    private static Style NavStyle(string align) =>
        BeautyTheme.Cached("nav" + align, () => LiteWindow.ParseStyle(NavBtnXaml, ("@HA", align), ("@CR", BeautyTheme.RStr(12))));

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
        CornerRadius = new CornerRadius(BeautyTheme.R(radius)),
        Padding = new Thickness(pad),
        BorderThickness = new Thickness(1),
        Background = BeautyTheme.CardBg,
        BorderBrush = BeautyTheme.CardBorder,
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
            Foreground = B(BeautyTheme.Sub),
            Margin = new Thickness(2, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });
        return new Border { Child = s, Margin = new Thickness(0, 0, 0, 16) };
    }

    private void StyleCombo(ComboBox box, string tip)
    {
        box.Style = BeautyTheme.ComboStyle();
        box.ItemContainerStyle = BeautyTheme.ComboItemStyle();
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
        box.GotKeyboardFocus += (_, _) => border.BorderBrush = B("#AA" + BeautyTheme.Hi.TrimStart('#'));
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
            CornerRadius = new CornerRadius(BeautyTheme.R(9)),
            Background = BeautyTheme.Grad,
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
            CornerRadius = new CornerRadius(BeautyTheme.R(12)),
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
        var compact = BeautyTheme.Look.Sidebar == "compact";
        var stack = new Grid();
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Marca
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = compact ? new Thickness(0, 0, 0, 26) : new Thickness(6, 0, 0, 26),
            HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left
        };
        var logoImg = MakeLogoImage(44);
        if (logoImg != null)
        {
            logoImg.Margin = compact ? new Thickness(0) : new Thickness(0, 0, 12, 0);
            brand.Children.Add(logoImg);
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
        if (!compact) brand.Children.Add(names);
        stack.Children.Add(brand);

        // Abas
        AddNavItems();

        var navGrid = new Grid();
        var pill = new Grid { Height = 46, VerticalAlignment = VerticalAlignment.Top, RenderTransform = _pillT };
        pill.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(BeautyTheme.R(12)),
            BorderThickness = new Thickness(1),
            BorderBrush = BeautyTheme.PillBorder,
            Background = BeautyTheme.PillBg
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
        var style = NavStyle(compact ? "Center" : "Left");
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
                TextAlignment = TextAlignment.Center,
                Foreground = B(MutedC),
                VerticalAlignment = VerticalAlignment.Center
            };
            it.Label = Txt(it.Title, 15, SoftC, FontWeights.SemiBold);
            it.Label.VerticalAlignment = VerticalAlignment.Center;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(it.Icon);
            row.Children.Add(it.Label);
            it.Label.Margin = new Thickness(8, 0, 0, 0);
            if (compact) it.Label.Visibility = Visibility.Collapsed;

            it.Btn = new Button
            {
                Height = 46,
                Margin = new Thickness(0, 0, 0, NavPitch - 46),
                Padding = compact ? new Thickness(0) : new Thickness(18, 0, 0, 0),
                Style = style,
                Content = row,
                ToolTip = (it.Tip.Length > 0 ? it.Tip : it.Title) + (i < 9 ? "  (Ctrl+" + (i + 1) + ")" : "")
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
            Background = BeautyTheme.GradDiag,
            Child = _chipInitial,
            Margin = compact ? new Thickness(0) : new Thickness(0, 0, 10, 0)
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
        if (!compact) chipRow.Children.Add(who);

        var chip = new Button
        {
            Height = 58,
            Padding = compact ? new Thickness(0) : new Thickness(12, 0, 8, 0),
            Style = NavStyle(compact ? "Center" : "Left"),
            Content = chipRow,
            ToolTip = "Trocar ou adicionar conta"
        };
        chip.Click += (_, _) => OpenAccounts();

        var bottom = new StackPanel();
        bottom.Children.Add(chip);
        if (!compact) bottom.Children.Add(new TextBlock
        {
            Text = Updater.CurrentText + "  ·  modo Beautiful",
            FontSize = 10.5,
            Foreground = B("#6E749B"),
            Margin = new Thickness(14, 8, 0, 0)
        });
        Grid.SetRow(bottom, 3);
        stack.Children.Add(bottom);

        return new Border
        {
            Margin = new Thickness(18, 18, 8, 18),
            Padding = compact ? new Thickness(10, 22, 10, 14) : new Thickness(14, 22, 14, 14),
            CornerRadius = new CornerRadius(BeautyTheme.R(22)),
            BorderThickness = new Thickness(1),
            Background = BeautyTheme.PanelBg,
            BorderBrush = BeautyTheme.PanelBorder,
            Child = stack
        };
    }

    // ---------- Menu em cima (só ícones) ----------

    private static bool IsTop => BeautyTheme.Look.Sidebar == "top";
    private static double TopBtnW => BeautyTheme.Look.NavLabels ? 74 : 52;
    private static double TopBtnH => BeautyTheme.Look.NavLabels ? 60 : 46;
    private const double TopGap = 4;
    private static double TopPitch => TopBtnW + TopGap;

    private void AddNavItems()
    {
        // 7 ícones no menu. Mods, Perfil e Ajustes são grupos com um seletor no alto (ver BeautifulWindow.Groups.cs).
        _nav.Add(new NavItem { Tag = "Home", Title = "Início", Glyph = "\uE80F", Build = BuildHome, OnShow = RefreshHome });
        _nav.Add(new NavItem { Tag = "Versions", Title = "Jogar", Tip = "Jogar: escolher a versão e o modo (Vanilla, Forge, Fabric…)", Glyph = "\uE768", Build = BuildVersions, OnShow = RefreshVersionsPage });
        _nav.Add(MakeGroup("ModsHub", "Mods", "\uE74C", "Mods: procurar mods e a biblioteca (mods instalados e modpacks)",
            new SubPage { Tag = "ModsNative", Label = "Explorar", Build = BuildMods, OnShow = OnModsShown },
            new SubPage { Tag = "Mods", Label = "Biblioteca", Build = () => BuildHosted("Mods"), OnShow = () => _main.BeautyActivatePage("Mods") }));
        // Telas do modo completo, encaixadas aqui:
        _nav.Add(new NavItem { Tag = "Skins", Title = "Skins", Tip = "Skins: escolher skin e criar a sua", Glyph = "\uE70F", Build = () => BuildHosted("Skins"), OnShow = () => _main.BeautyActivatePage("Skins") });
        _nav.Add(new NavItem { Tag = "Friends", Title = "Conversas", Tip = "Conversas com amigos e Discord", Glyph = "\uE8BD", Build = BuildFriendsWithDiscord, OnShow = () => { _main.BeautyActivatePage("Friends"); _discordHost?.Shown(); }, OnHide = () => _discordHost?.Hidden() });
        _nav.Add(MakeGroup("Me", "Perfil", "\uE77B", "Perfil e Golden Moon",
            new SubPage { Tag = "Profile", Label = "Perfil", Build = BuildProfile, OnShow = RefreshProfileUi },
            new SubPage { Tag = "Golden", Label = "Golden Moon", Build = () => BuildHosted("Golden"), OnShow = () => _main.BeautyActivatePage("Golden") }));
        _nav.Add(MakeGroup("Settings", "Ajustes", "\uE713", "Ajustes e visual do launcher",
            new SubPage { Tag = "Settings", Label = "Ajustes", Build = BuildSettings },
            new SubPage { Tag = "Visual", Label = "Visual", Build = BuildVisual, OnShow = RestoreVisualScroll }));
    }

    // O logo do launcher (o que a pessoa escolheu na aba Visual). Clicar leva para a aba Visual, onde dá para trocar.
    private Image? MakeLogoImage(double size)
    {
        try
        {
            var img = new Image
            {
                Source = LogoStore.Load(_main.SplashIconChoice, (int)(size * 3)),
                Width = size,
                Height = size,
                Cursor = Cursors.Hand,
                ToolTip = "Trocar o ícone (aba Visual)"
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            HoverLift(img, 1.12);
            img.MouseLeftButtonUp += (_, _) => NavigateTag("Visual");
            return img;
        }
        catch { return null; }
    }

    private Border BuildTopBar()
    {
        AddNavItems();
        var labels = BeautyTheme.Look.NavLabels;

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Esquerda: logo + nome
        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        var logo = MakeLogoImage(42);
        if (logo != null)
        {
            logo.Margin = new Thickness(0, 0, 12, 0);
            brand.Children.Add(logo);
        }
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Txt("MOONLIGHT", 17, "#FFFFFF", FontWeights.Bold));
        names.Children.Add(new TextBlock
        {
            Text = "B E A U T I F U L",
            FontSize = 8.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = B(Pink),
            Margin = new Thickness(1, 1, 0, 0)
        });
        brand.Children.Add(names);
        g.Children.Add(brand);

        // Centro: pílula que desliza + ícones
        var navGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
        var pill = new Grid
        {
            Width = TopBtnW,
            Height = TopBtnH,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransform = _pillT
        };
        pill.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(BeautyTheme.R(14)),
            BorderThickness = new Thickness(1),
            BorderBrush = BeautyTheme.PillBorder,
            Background = BeautyTheme.PillBg,
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = BeautyTheme.C(BeautyTheme.A1),
                BlurRadius = 18,
                ShadowDepth = 0,
                Opacity = 0.45
            }
        });
        pill.Children.Add(new Border
        {
            Width = 20,
            Height = 3,
            CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 3),
            Background = BeautyTheme.Grad
        });
        navGrid.Children.Add(pill);

        var list = new StackPanel { Orientation = Orientation.Horizontal };
        var style = NavStyle("Center");
        for (var i = 0; i < _nav.Count; i++)
        {
            var idx = i;
            var it = _nav[i];
            it.Icon = new TextBlock
            {
                Text = it.Glyph,
                FontFamily = Mdl,
                FontSize = labels ? 18 : 21,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = B(MutedC)
            };
            it.Label = Txt(it.Title, 11, SoftC, FontWeights.SemiBold);
            it.Label.HorizontalAlignment = HorizontalAlignment.Center;
            it.Label.Margin = new Thickness(0, 3, 0, 0);
            if (!labels) it.Label.Visibility = Visibility.Collapsed;

            var col = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            col.Children.Add(it.Icon);
            col.Children.Add(it.Label);

            it.Btn = new Button
            {
                Width = TopBtnW,
                Height = TopBtnH,
                Margin = new Thickness(0, 0, TopGap, 0),
                Padding = new Thickness(0),
                Style = style,
                Content = col,
                ToolTip = (it.Tip.Length > 0 ? it.Tip : it.Title) + (i < 9 ? "  (Ctrl+" + (i + 1) + ")" : "")
            };
            it.Btn.Click += (_, _) => Navigate(idx);
            list.Children.Add(it.Btn);
        }
        navGrid.Children.Add(list);
        // o último botão não precisa da folga da direita
        navGrid.Margin = new Thickness(0, 0, -TopGap, 0);
        Grid.SetColumn(navGrid, 1);
        g.Children.Add(navGrid);

        // Direita: perfil (foto, nome, anel animado). Clicar abre o cartão do perfil.
        var chip = BuildProfileChip();
        Grid.SetColumn(chip, 2);
        g.Children.Add(chip);

        _topNames = names;
        SizeChanged += (_, _) => UpdateTopCompact();

        return new Border
        {
            Margin = new Thickness(18, 16, 18, 8),
            Padding = new Thickness(16, 8, 10, 8),
            CornerRadius = new CornerRadius(BeautyTheme.R(26)),
            BorderThickness = new Thickness(1),
            Background = BeautyTheme.PanelBg,
            BorderBrush = BeautyTheme.PanelBorder,
            Child = g
        };
    }

    private void MovePill(int index)
    {
        var top = IsTop;
        var a = new DoubleAnimation(index * (top ? TopPitch : NavPitch), TimeSpan.FromMilliseconds(460))
        {
            EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut }
        };
        _pillT.BeginAnimation(top ? TranslateTransform.XProperty : TranslateTransform.YProperty, a);
        for (var i = 0; i < _nav.Count; i++)
        {
            _nav[i].Icon.Foreground = B(i == index ? Pink : MutedC);
            _nav[i].Label.Foreground = B(i == index ? "#FFFFFF" : SoftC);
        }
    }

    private void Navigate(int index)
    {
        if (index < 0 || index >= _nav.Count || index == _currentIndex) return;

        if (_currentIndex >= 0 && _currentIndex < _nav.Count) _nav[_currentIndex].OnHide?.Invoke();   // a aba que sai dorme (ex.: fecha o Discord)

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
            if (index == VisualTab && _startTab == VisualTab && _visualOffset > 1)
            {
                var off = _visualOffset;
                _visualOffset = 0;
                Dispatcher.BeginInvoke(() => sv.ScrollToVerticalOffset(off), DispatcherPriority.Loaded);
            }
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
        if (IsTop)
            _sideT.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-50, 0, TimeSpan.FromMilliseconds(700)) { EasingFunction = ease });
        else
            _sideT.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-60, 0, TimeSpan.FromMilliseconds(700)) { EasingFunction = ease });
    }

    // =====================================================================
    //  Aba Início
    // =====================================================================

    private static readonly string[] Tips =
    {
        "Dica: na aba Mods dá para ligar as legendas em português sem mudar o nome de nenhum mod.",
        "Dica: use Ctrl+1 a Ctrl+7 para pular entre as abas.",
        "Dica: na aba Visual dá para trocar cores, fundo, letras e até usar uma imagem sua.",
        "Dica: copie o código do seu tema na aba Visual e mande para um amigo.",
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
            Foreground = B(BeautyTheme.Sub),
            Margin = new Thickness(2, 6, 0, 16)
        });
        var pills = new StackPanel { Orientation = Orientation.Horizontal };
        pills.Children.Add(Pill(_homeLoader, true));
        pills.Children.Add(Pill(_homeMc, false));
        left.Children.Add(pills);

        var play = new Button
        {
            Content = "JOGAR  ▶",
            Width = 230,
            Height = 56,
            FontSize = 18,
            FontWeight = FontWeights.Bold,
            Style = BeautyTheme.AccentButton("16", "26")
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
        var ga = BeautyTheme.C(BeautyTheme.A1);
        var gb = BeautyTheme.C(BeautyTheme.A2);
        var glow = new Ellipse
        {
            Width = 280,
            Height = 280,
            Opacity = 0.5,
            IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(0x88, ga.R, ga.G, ga.B), Color.FromArgb(0, gb.R, gb.G, gb.B))
        };
        Loop(glow, OpacityProperty, 0.3, 0.75, 3.6);
        moon.Children.Add(glow);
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

        // Atalhos rápidos
        var quick = new WrapPanel();
        Button Quick(string text, Action act)
        {
            var b = new Button { Content = text, Height = 38, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(0, 0, 10, 0), Style = BeautyTheme.GlassButton("11") };
            b.Click += (_, _) => act();
            return b;
        }
        quick.Children.Add(Quick("🧩  Procurar mods", () => NavigateTag("ModsNative")));
        quick.Children.Add(Quick("🎨  Personalizar o visual", () => NavigateTag("Visual")));
        quick.Children.Add(Quick("📁  Pasta do jogo", () => _main.LiteOpenFolder("")));
        quick.Children.Add(Quick("🌠  Estrela cadente", ShootingStar));
        var quickCard = Card(quick, 14, 14);
        quickCard.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(quickCard);

        // Dica
        var tipRow = new Grid();
        tipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tipRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tipRow.Children.Add(new Border
        {
            Width = 4,
            Height = 24,
            CornerRadius = new CornerRadius(2),
            Background = BeautyTheme.GradVert,
            Margin = new Thickness(0, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center
        });
        var tipText = Txt(Tips[_rng.Next(Tips.Length)], 13.5, SoftC, null, true);
        Grid.SetColumn(tipText, 1);
        tipRow.Children.Add(tipText);
        var tip = Card(tipRow, 16, 14);
        tip.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(tip);

        return Scroll(stack);
    }

    private static Border Pill(TextBlock t, bool accent)
    {
        t.FontSize = 13;
        t.FontWeight = FontWeights.SemiBold;
        t.Foreground = B(accent ? "#FFFFFF" : SoftC);
        return new Border
        {
            Child = t,
            Padding = new Thickness(14, 7, 14, 7),
            Margin = new Thickness(0, 0, 8, 0),
            CornerRadius = new CornerRadius(BeautyTheme.R(20)),
            BorderThickness = new Thickness(1),
            BorderBrush = accent ? BeautyTheme.PillBorder : B("#33FFFFFF"),
            Background = accent ? BeautyTheme.PillBg : B("#1CFFFFFF")
        };
    }

    private static UIElement StatCard(string glyph, string label, TextBlock value)
    {
        value.FontSize = 24;
        value.FontWeight = FontWeights.Bold;
        value.Foreground = Brushes.White;
        value.TextTrimming = TextTrimming.CharacterEllipsis;

        var s = new StackPanel();
        s.Children.Add(new Border
        {
            Width = 36,
            Height = 36,
            CornerRadius = new CornerRadius(BeautyTheme.R(11)),
            Background = BeautyTheme.PillBg,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10),
            Child = new TextBlock
            {
                Text = glyph,
                FontFamily = Mdl,
                FontSize = 18,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        });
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
        _homeLoader.Text = MainWindow.LiteLoaderTitle(_main.LiteLoader);
        _homeMc.Text = "Minecraft " + ver;
        _statVersion.Text = ver;
        _statInstalled.Text = _main.BeautyInstalledCount.ToString();
        _statMods.Text = _main.BeautyModsCount().ToString();
        _statRam.Text = $"{_main.LiteRam} MB";
    }

    // =====================================================================
    //  Aba Jogar
    // =====================================================================

    // Barra de carregamento + o boneco da skin da pessoa correndo em cima dela (ver SkinRunner.cs).
    private sealed class RunnerBar : Grid
    {
        public readonly ProgressBar Bar;
        public readonly SkinRunner Runner;
        private bool _open;

        public RunnerBar(ProgressBar bar, double scale)
        {
            Bar = bar;
            Runner = new SkinRunner { Scale = scale, Height = 0, VerticalAlignment = VerticalAlignment.Bottom };
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Children.Add(Runner);
            Grid.SetRow(bar, 1);
            Children.Add(bar);
        }

        // A faixa do boneco abre quando o jogo começa a carregar e fecha quando termina (some sem deixar buraco).
        public void Open(bool open)
        {
            if (_open == open) return;
            _open = open;
            var to = open ? Runner.WantedHeight : 0;
            Runner.BeginAnimation(HeightProperty,
                new DoubleAnimation(to, TimeSpan.FromMilliseconds(open ? 260 : 200))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }
    }

    private RunnerBar MakeBar(double scale = 2)
    {
        var bar = new ProgressBar
        {
            Style = BeautyTheme.BarStyle(),
            Height = 5,
            Visibility = Visibility.Hidden
        };
        _bars.Add(bar);
        var rb = new RunnerBar(bar, scale);
        _runnerBars.Add(rb);
        return rb;
    }

    /// <summary>
    /// Chamado pela janela principal quando o jogo já está pronto para abrir: o boneco corre até o fim da barra,
    /// dá um tchauzinho e só então o Minecraft abre. Se não há barra à vista (outra aba), não espera nada.
    /// </summary>
    internal async Task PlayRunnerFinishAsync()
    {
        Tick();   // garante que o boneco já começou, mesmo que o jogo estivesse pronto rapidinho
        var waits = _runnerBars.Where(r => r.IsVisible && r.Runner.Active).Select(r => r.Runner.FinishAsync()).ToList();
        if (waits.Count == 0) return;
        await Task.WhenAny(Task.WhenAll(waits), Task.Delay(7000));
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

        var check = BeautyTheme.CheckStyle();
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
        _ramSlider.Style = BeautyTheme.SliderStyle();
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
            Style = BeautyTheme.AccentButton("16", "24")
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

        // Parado, o relógio quase não acorda; baixando/abrindo o jogo, acompanha de perto.
        var wanted = TimeSpan.FromMilliseconds(busy ? 250 : 900);
        if (_timer.Interval != wanted) _timer.Interval = wanted;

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

        foreach (var rb in _runnerBars)
        {
            if (busy)
            {
                if (!rb.IsVisible) continue;                       // essa tela não está à vista: nem gasta
                if (!rb.Runner.Active)
                {
                    var (png, slim) = _main.BeautyCurrentSkin();   // a skin de agora (pode ter trocado)
                    rb.Runner.SetSkin(png, slim);
                    rb.Open(true);
                    rb.Runner.Begin();
                }
                rb.Runner.SetProgress(rb.Bar.IsIndeterminate || rb.Bar.Maximum <= 0 ? -1 : rb.Bar.Value / rb.Bar.Maximum);
            }
            else if (rb.Runner.Active)
            {
                rb.Runner.Stop();
                rb.Open(false);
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
            RefreshProfileUi();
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

    private static string LoaderEmoji(Loader l) => l switch
    {
        Loader.Vanilla => "🍃",
        Loader.OptiFine => "⚡",
        Loader.Forge => "🔨",
        Loader.Fabric => "🧵",
        Loader.NeoForge => "🦊",
        Loader.ForgeOptiFine => "🔨⚡",
        _ => "🧩"
    };

    // Banner (pixel art) de cada tipo de versão, em cache (pincel congelado e compartilhado).
    private static ImageBrush? VersionArt(string art)
    {
        if (VerArt.TryGetValue(art, out var hit)) return hit;
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri($"pack://application:,,,/Assets/versions/{art}.png", UriKind.Absolute);
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.EndInit();
            bi.Freeze();
            var brush = new ImageBrush(bi) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
            brush.Freeze();
            VerArt[art] = brush;
            return brush;
        }
        catch
        {
            return null;
        }
    }

    private FrameworkElement BuildVersions()
    {
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        root.Children.Add(Header("Versões e modos", "Escolha o modo (Vanilla, Fabric, Forge…) e a versão aqui mesmo. É só tocar e jogar lá embaixo."));

        // ---- Modos (os "programas") ----
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        _loaderChips.Clear();
        foreach (var l in Enum.GetValues<Loader>())
        {
            var loader = l;
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(new TextBlock { Text = LoaderEmoji(l), FontSize = 15, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            label.Children.Add(Txt(MainWindow.LiteLoaderTitle(l), 13.5, "#FFFFFF", FontWeights.SemiBold));
            var chip = new Border
            {
                Height = 40,
                Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(0, 0, 10, 8),
                CornerRadius = new CornerRadius(BeautyTheme.R(20)),
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand,
                Child = label,
                ToolTip = MainWindow.BeautyLoaderDesc(l)
            };
            chip.MouseLeftButtonUp += (_, _) =>
            {
                if (_main.LiteLoader == loader) return;
                _main.LiteSetLoader(loader);
                UpdateLoaderChips();
                RefreshVersions();
            };
            HoverLift(chip, 1.05);
            _loaderChips[l] = chip;
            chips.Children.Add(chip);
        }
        Grid.SetRow(chips, 1);
        root.Children.Add(chips);

        // ---- Busca ----
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 14) };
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
        Grid.SetRow(bar, 2);
        root.Children.Add(bar);

        _verWrap = new WrapPanel();
        var sv = Scroll(_verWrap);
        Grid.SetRow(sv, 3);
        root.Children.Add(sv);

        // ---- Barra de jogar (fica sempre embaixo) ----
        _verBarText = Txt("", 15, "#FFFFFF", FontWeights.Bold);
        _verBarText.VerticalAlignment = VerticalAlignment.Center;
        _verBarText.TextTrimming = TextTrimming.CharacterEllipsis;
        var play = new Button
        {
            Content = "JOGAR  ▶",
            Width = 190,
            Height = 46,
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Style = BeautyTheme.AccentButton("14", "22")
        };
        play.Click += (_, _) => DoPlay();
        _playButtons.Add(play);

        var barRow = new Grid();
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        barRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        barRow.Children.Add(_verBarText);
        Grid.SetColumn(play, 1);
        barRow.Children.Add(play);

        var playStack = new StackPanel();
        playStack.Children.Add(barRow);
        var pbar = MakeBar(1.5);
        pbar.Margin = new Thickness(0, 10, 0, 0);
        playStack.Children.Add(pbar);
        var pstatus = MakeStatus();
        pstatus.Margin = new Thickness(0, 4, 0, 0);
        playStack.Children.Add(pstatus);
        var playCard = Card(playStack, 14, 18);
        playCard.Margin = new Thickness(0, 12, 0, 0);
        Grid.SetRow(playCard, 4);
        root.Children.Add(playCard);

        UpdateLoaderChips();
        return root;
    }

    private void UpdateLoaderChips()
    {
        var cur = _main.LiteLoader;
        foreach (var (l, chip) in _loaderChips)
        {
            var on = l == cur;
            chip.Background = on ? BeautyTheme.Grad : B("#1CFFFFFF");
            chip.BorderBrush = on ? B("#CCFFFFFF") : B("#33FFFFFF");
        }
    }

    private void RefreshVersionsPage()
    {
        if (_verWrap == null) return;

        UpdateLoaderChips();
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
            var theme = VersionLore.For(v);
            var accent = BeautyTheme.TryHex(theme.Accent, out var ah) ? ah : Pink;

            // Banner de pixel art da versão, com o emoji da atualização
            var banner = new Border
            {
                Height = 70,
                CornerRadius = new CornerRadius(BeautyTheme.R(15), BeautyTheme.R(15), 0, 0),
                Background = (Brush?)VersionArt(theme.Art) ?? B(accent)
            };
            RenderOptions.SetBitmapScalingMode(banner, BitmapScalingMode.NearestNeighbor);
            var bannerGrid = new Grid();
            bannerGrid.Children.Add(new Border
            {
                CornerRadius = banner.CornerRadius,
                Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xB0, 8, 10, 30), 90)
            });
            bannerGrid.Children.Add(new TextBlock
            {
                Text = theme.Emoji,
                FontSize = 20,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 9, 0)
            });
            if (installed)
                bannerGrid.Children.Add(new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(8, 8, 0, 0),
                    Padding = new Thickness(7, 2, 7, 2),
                    CornerRadius = new CornerRadius(8),
                    Background = B("#CC0B3B22"),
                    Child = Txt("✔ Baixada", 10.5, "#86EFAC", FontWeights.SemiBold)
                });
            banner.Child = bannerGrid;

            var info = new StackPanel { Margin = new Thickness(12, 8, 10, 8) };
            info.Children.Add(Txt(v, 19, "#FFFFFF", FontWeights.Bold));
            var sub = Txt(theme.Name, 11, MutedC);
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            info.Children.Add(sub);

            var body = new StackPanel();
            body.Children.Add(banner);
            body.Children.Add(info);

            var card = new Border
            {
                Width = 176,
                CornerRadius = new CornerRadius(BeautyTheme.R(16)),
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand,
                Child = body,
                ToolTip = theme.Description
            };
            card.MouseLeftButtonUp += (_, _) =>
            {
                _main.LiteSelectVersion(version);
                RefreshVersions();
            };
            HoverLift(card);
            _verCards[v] = card;
            var wrap = new Border { Child = card, Margin = new Thickness(0, 0, 12, 12) };
            _verWrap.Children.Add(wrap);
            if (i < 24) Reveal(wrap, i * 22, 14);   // só os primeiros animam (150 animações juntas pesavam)
            i++;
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
            card.Background = on ? BeautyTheme.SelBg : BeautyTheme.CardBg;
            card.Effect = on
                ? new System.Windows.Media.Effects.DropShadowEffect { Color = BeautyTheme.C(BeautyTheme.A1), BlurRadius = 20, ShadowDepth = 0, Opacity = 0.55 }
                : null;
        }
        if (_verBarText != null)
            _verBarText.Text = $"{LoaderEmoji(_main.LiteLoader)}  {MainWindow.LiteLoaderTitle(_main.LiteLoader)}   ·   {sel ?? "escolha uma versão"}";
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
            Style = BeautyTheme.AccentButton("11", "14")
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
        _modsPrev = new Button { Content = "‹", Width = 38, Height = 34, FontSize = 18, Style = BeautyTheme.GlassButton("10") };
        _modsNext = new Button { Content = "›", Width = 38, Height = 34, FontSize = 18, Style = BeautyTheme.GlassButton("10") };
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
        _main.BeautyColorize(items);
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
            Margin = new Thickness(0, -36, 14, 0),
            BorderBrush = B("#FF171A33"),
            BorderThickness = new Thickness(3),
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
            Style = BeautyTheme.AccentButton("10", "10"),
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

        // Banner no alto do cartão (a imagem do mod ou, sem banner, a cor dele), com o ícone por cima.
        grid.Margin = new Thickness(16, 0, 16, 16);
        var body = new StackPanel();
        body.Children.Add(BuildModBanner(item));
        body.Children.Add(grid);
        var card = Card(body, 0, 18);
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

    // Faixa de cima do cartão do mod: o banner do Modrinth/CurseForge; sem banner, um degradê com a cor do mod
    // (a que o site informa ou a tirada da foto) e bolhas suaves, para nenhum cartão ficar sem graça.
    private UIElement BuildModBanner(ContentItem item)
    {
        var r = BeautyTheme.R(18);
        var holder = new Border
        {
            Height = 96,
            CornerRadius = new CornerRadius(Math.Max(0, r - 1), Math.Max(0, r - 1), 0, 0),
            ClipToBounds = true,
            Background = item.Accent.Strip
        };
        var layers = new Grid();
        holder.Child = layers;

        var tint = new Border { Background = item.Accent.Strip };
        layers.Children.Add(tint);
        item.Accent.PropertyChanged += (_, _) => Dispatcher.InvokeAsync(() => tint.Background = item.Accent.Strip);

        // bolhas decorativas (aparecem melhor quando não há banner)
        var bubbles = new Canvas { IsHitTestVisible = false };
        var seed = (item.Title ?? "").GetHashCode() & 0x7FFFFFFF;
        for (var k = 0; k < 3; k++)
        {
            var size = 46 + (seed >> (k * 3)) % 60;
            var bub = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(Color.FromArgb((byte)(26 + k * 8), 255, 255, 255))
            };
            Canvas.SetLeft(bub, 30 + ((seed >> (k * 5)) % 300));
            Canvas.SetTop(bub, -size / 3.0 + ((seed >> (k * 7)) % 40));
            bubbles.Children.Add(bub);
        }
        layers.Children.Add(bubbles);

        if (item.BannerUrl.StartsWith("http"))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(item.BannerUrl);
                bmp.DecodePixelWidth = 744;
                bmp.EndInit(); // sem OnLoad: baixa em segundo plano e não trava a tela
                var img = new Image { Source = bmp, Stretch = Stretch.UniformToFill, Opacity = 0 };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                void FadeIn() => img.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)));
                if (bmp.IsDownloading)
                    bmp.DownloadCompleted += (_, _) => FadeIn();
                else
                    FadeIn();
                bmp.DownloadFailed += (_, _) => layers.Children.Remove(img);
                layers.Children.Add(img);
            }
            catch { /* sem banner: fica a cor do mod */ }
        }

        // escurece embaixo para o ícone e o texto ficarem legíveis
        layers.Children.Add(new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush(Color.FromArgb(0, 10, 12, 30), Color.FromArgb(0x99, 10, 12, 30), 90)
        });
        return holder;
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
        var check = BeautyTheme.CheckStyle();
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
            var b = new Button { Content = text, Height = 38, Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(0, 0, 10, 10), Style = BeautyTheme.GlassButton("11") };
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

        // Desempenho
        var perf = new StackPanel();
        perf.Children.Add(Txt("Desempenho", 17, "#FFFFFF", FontWeights.Bold));
        var perfHint = Txt("Limite de quadros das animações (vale também nos outros modos). Menos quadros gasta menos processador, placa de vídeo e bateria. Vale na próxima vez que o launcher abrir.", 12.5, MutedC, null, true);
        perfHint.Margin = new Thickness(0, 4, 0, 12);
        perf.Children.Add(perfHint);
        var caps = new[] { 0, 30, 20 };
        var capIdx = Math.Max(0, Array.IndexOf(caps, _main.BeautyFpsCap));
        var capNote = Txt("", 12, MutedC);
        capNote.Margin = new Thickness(2, 10, 0, 0);
        var capSeg = Segmented(new[] { "⚡ Padrão (60)", "🍃 30 quadros", "🔋 20 quadros" }, capIdx, 130, i =>
        {
            _main.BeautyFpsCap = caps[i];
            capNote.Text = "Salvo. Feche e abra o launcher para valer.";
        });
        perf.Children.Add(capSeg.Root);
        perf.Children.Add(capNote);
        var perfCard = Card(perf, 22, 18);
        perfCard.Margin = new Thickness(0, 14, 0, 0);
        stack.Children.Add(perfCard);

        return Scroll(stack);
    }

    // =====================================================================
    //  Aba Visual (personalização)
    // =====================================================================

    private static readonly string[] SwatchAccent =
    {
        "#F0609E", "#FF6B6B", "#FF9F43", "#FFD54F", "#A3E635", "#4ADE80", "#2DD4BF",
        "#22D3EE", "#38BDF8", "#60A5FA", "#9B5CF0", "#C084FC", "#F472B6", "#FFFFFF"
    };

    private static readonly string[] SwatchBg =
    {
        "#07091A", "#000000", "#0F172A", "#1A0B2E", "#06190F", "#1F0A12", "#111214", "#0A1F2E"
    };

    private static StackPanel Section(string title, string sub)
    {
        var s = new StackPanel();
        s.Children.Add(Txt(title, 17, "#FFFFFF", FontWeights.Bold));
        var t = Txt(sub, 12.5, MutedC, null, true);
        t.Margin = new Thickness(0, 4, 0, 12);
        s.Children.Add(t);
        return s;
    }

    private static Border SectionCard(StackPanel content)
    {
        var c = Card(content, 22, 18);
        c.Margin = new Thickness(0, 0, 0, 14);
        return c;
    }

    private static Border Dot(string hex, double size, double overlap = 0) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = B(hex),
        BorderBrush = B("#88FFFFFF"),
        BorderThickness = new Thickness(1.5),
        Margin = new Thickness(overlap, 0, 0, 0)
    };

    private void SetLookMsg(string text)
    {
        if (_lookMsg != null) _lookMsg.Text = text;
    }

    // Guarda o visual e refaz a janela com ele (mesma posição, mesma aba, mesmo ponto da rolagem).
    private void ApplyLookNow()
    {
        _applyTimer?.Stop();
        if (_visualScroll != null) _visualOffset = _visualScroll.VerticalOffset;
        BeautyTheme.Commit();
        _main.BeautyReopen(_currentIndex < 0 ? 0 : _currentIndex);
    }

    // Controles deslizantes: espera a pessoa parar de arrastar para aplicar.
    private void ScheduleApply()
    {
        if (_applyTimer == null)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            timer.Tick += (_, _) =>
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed) return; // ainda arrastando
                timer.Stop();
                ApplyLookNow();
            };
            _applyTimer = timer;
        }
        _applyTimer.Stop();
        _applyTimer.Start();
    }

    private UIElement SliderRow(string label, double min, double max, double step, double value,
        Func<double, string> format, Action<double> set)
    {
        var s = new StackPanel { Margin = new Thickness(0, 12, 0, 2) };
        var head = new Grid();
        head.Children.Add(FieldLabel(label));
        var shown = Txt(format(value), 12.5, SoftC);
        shown.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(shown);
        s.Children.Add(head);

        var sl = new Slider
        {
            Minimum = min,
            Maximum = max,
            TickFrequency = step,
            SmallChange = step,
            LargeChange = step * 2,
            IsSnapToTickEnabled = true,
            Value = Math.Clamp(value, min, max),
            Style = BeautyTheme.SliderStyle()
        };
        sl.ValueChanged += (_, e) =>
        {
            shown.Text = format(e.NewValue);
            set(e.NewValue);
            ScheduleApply();
        };
        s.Children.Add(sl);
        return s;
    }

    private Button ActionButton(string text, Action act)
    {
        var b = new Button
        {
            Content = text,
            Height = 38,
            Padding = new Thickness(16, 0, 16, 0),
            Margin = new Thickness(0, 0, 10, 8),
            Style = BeautyTheme.GlassButton("11")
        };
        b.Click += (_, _) => act();
        return b;
    }

    private UIElement PresetTile(BeautyPreset p)
    {
        var on = BeautyTheme.Look.Preset == p.Key;
        var dots = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };
        dots.Children.Add(Dot(p.A1, 22));
        dots.Children.Add(Dot(p.A2, 22, -7));

        var art = new Border
        {
            Height = 54,
            CornerRadius = new CornerRadius(BeautyTheme.R(10)),
            Background = new LinearGradientBrush(BeautyTheme.C(p.Bg0), BeautyTheme.C(p.Bg2), 60),
            Child = dots
        };

        var s = new StackPanel();
        s.Children.Add(art);
        var name = Txt(p.Emoji + "  " + p.Name, 13, "#FFFFFF", FontWeights.SemiBold);
        name.Margin = new Thickness(2, 8, 0, 0);
        s.Children.Add(name);

        var tile = new Border
        {
            Width = 160,
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 12, 12),
            CornerRadius = new CornerRadius(BeautyTheme.R(14)),
            BorderThickness = new Thickness(1.5),
            BorderBrush = on ? B(Pink) : B("#33FFFFFF"),
            Background = B("#18FFFFFF"),
            Cursor = Cursors.Hand,
            Child = s
        };
        HoverLift(tile, 1.04);
        tile.MouseLeftButtonUp += (_, _) =>
        {
            BeautyTheme.ApplyPreset(p.Key);
            ApplyLookNow();
        };
        return tile;
    }

    private UIElement ColorRow(string label, Func<string> get, Action<string> set, string[] quick)
    {
        var col = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        col.Children.Add(FieldLabel(label));

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var preview = Dot(get(), 34);
        preview.Margin = new Thickness(0, 0, 10, 0);
        preview.Cursor = Cursors.Hand;
        preview.ToolTip = "Abrir o seletor de cores";
        row.Children.Add(preview);

        var field = Field(out var tb, "#RRGGBB", 130);
        tb.Text = get();
        row.Children.Add(field);

        var apply = new Button
        {
            Content = "Aplicar",
            Height = 38,
            Padding = new Thickness(16, 0, 16, 0),
            Margin = new Thickness(10, 0, 0, 0),
            Style = BeautyTheme.GlassButton("11")
        };
        void Commit()
        {
            if (BeautyTheme.TryHex(tb.Text, out var parsed))
            {
                set(parsed);
                ApplyLookNow();
            }
            else
            {
                tb.Text = get();
                SetLookMsg("Código de cor inválido. Use 6 letras/números, como #FF4FA3.");
            }
        }
        apply.Click += (_, _) => Commit();
        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) Commit();
        };

        // Seletor de cores: quadrado, arco-íris, código, conta-gotas e últimas cores.
        void OpenPicker()
        {
            var picked = BeautyColorPicker.Pick(this, BeautyTheme.TryHex(tb.Text, out var cur) ? cur : get());
            if (picked == null) return;
            var recent = BeautyTheme.Look.RecentColors;
            recent.RemoveAll(c => string.Equals(c, picked, StringComparison.OrdinalIgnoreCase));
            recent.Insert(0, picked);
            if (recent.Count > 5) recent.RemoveRange(5, recent.Count - 5);
            set(picked);
            ApplyLookNow();
        }
        var pickBtn = new Button
        {
            Content = new TextBlock { Text = "\uE790", FontFamily = Mdl, FontSize = 16, Foreground = Brushes.White },
            Width = 38,
            Height = 38,
            Margin = new Thickness(10, 0, 0, 0),
            ToolTip = "Seletor de cores (com conta-gotas)",
            Style = BeautyTheme.GlassButton("11")
        };
        pickBtn.Click += (_, _) => OpenPicker();
        preview.MouseLeftButtonUp += (_, _) => OpenPicker();
        row.Children.Add(pickBtn);
        row.Children.Add(apply);
        col.Children.Add(row);

        var swatches = new WrapPanel();
        foreach (var color in quick)
        {
            var c = color;
            var dot = Dot(c, 28);
            dot.Margin = new Thickness(0, 0, 8, 8);
            dot.Cursor = Cursors.Hand;
            dot.ToolTip = c;
            dot.MouseLeftButtonUp += (_, _) =>
            {
                set(c);
                ApplyLookNow();
            };
            HoverLift(dot, 1.18);
            swatches.Children.Add(dot);
        }
        col.Children.Add(swatches);
        return col;
    }

    private bool PickBackgroundImage()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Escolha a imagem de fundo",
            Filter = "Imagens (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dlg.ShowDialog(this) != true) return false;

        if (!BeautyTheme.SetBackgroundImage(dlg.FileName, out var error))
        {
            SetLookMsg(error);
            return false;
        }
        ApplyLookNow();
        return true;
    }

    private FrameworkElement BuildVisual()
    {
        var look = BeautyTheme.Look;
        var check = BeautyTheme.CheckStyle();
        var stack = new StackPanel();
        stack.Children.Add(Header("Visual", "Deixe o Beautiful com a sua cara: temas, cores, fundo, vidro, letras e movimento."));

        // ---- Temas prontos ----
        var themes = Section("Temas prontos", "Toque num tema para aplicar. Depois dá para ajustar tudo por baixo.");
        var tiles = new WrapPanel();
        foreach (var preset in BeautyTheme.Presets) tiles.Children.Add(PresetTile(preset));
        themes.Children.Add(tiles);
        stack.Children.Add(SectionCard(themes));

        // ---- Ícone do launcher ----
        var icons = Section("Ícone do launcher", "O desenho que aparece no menu, na barra da janela e na abertura. Escolha um pronto ou use uma imagem sua.");
        var iconWrap = new WrapPanel();
        var currentIcon = _main.SplashIconChoice;
        foreach (var lp in LogoStore.Presets)
        {
            var key = lp.Key;
            var on = currentIcon == key;
            var pic = new Image { Width = 52, Height = 52, Margin = new Thickness(0, 0, 0, 6) };
            try { pic.Source = LogoStore.Load(key, 128); } catch { /* sem figura */ }
            RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            var cell = new StackPanel();
            cell.Children.Add(pic);
            var cap = Txt(lp.Label, 11.5, "#FFFFFF", FontWeights.SemiBold);
            cap.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(cap);
            var tile = new Border
            {
                Width = 96,
                Padding = new Thickness(8, 10, 8, 8),
                Margin = new Thickness(0, 0, 12, 12),
                CornerRadius = new CornerRadius(BeautyTheme.R(14)),
                BorderThickness = new Thickness(1.5),
                BorderBrush = on ? B(Pink) : B("#33FFFFFF"),
                Background = B("#18FFFFFF"),
                Cursor = Cursors.Hand,
                Child = cell
            };
            HoverLift(tile, 1.06);
            tile.MouseLeftButtonUp += (_, _) =>
            {
                _main.SetSplashIcon(key);
                ApplyLookNow();
            };
            iconWrap.Children.Add(tile);
        }
        if (LogoStore.HasCustom)
        {
            var pic = new Image { Width = 52, Height = 52, Margin = new Thickness(0, 0, 0, 6) };
            try { pic.Source = LogoStore.Load(LogoStore.CustomKey, 128); } catch { /* sem figura */ }
            var cell = new StackPanel();
            cell.Children.Add(pic);
            var cap = Txt("Sua imagem", 11.5, "#FFFFFF", FontWeights.SemiBold);
            cap.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(cap);
            var tile = new Border
            {
                Width = 96,
                Padding = new Thickness(8, 10, 8, 8),
                Margin = new Thickness(0, 0, 12, 12),
                CornerRadius = new CornerRadius(BeautyTheme.R(14)),
                BorderThickness = new Thickness(1.5),
                BorderBrush = currentIcon == LogoStore.CustomKey ? B(Pink) : B("#33FFFFFF"),
                Background = B("#18FFFFFF"),
                Cursor = Cursors.Hand,
                Child = cell
            };
            HoverLift(tile, 1.06);
            tile.MouseLeftButtonUp += (_, _) =>
            {
                _main.SetSplashIcon(LogoStore.CustomKey);
                ApplyLookNow();
            };
            iconWrap.Children.Add(tile);
        }
        icons.Children.Add(iconWrap);
        icons.Children.Add(ActionButton("🖼  Usar uma imagem minha…", () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Escolha a imagem do ícone",
                Filter = "Imagens (*.png;*.jpg;*.jpeg;*.bmp;*.ico)|*.png;*.jpg;*.jpeg;*.bmp;*.ico"
            };
            if (dlg.ShowDialog(this) != true) return;
            if (_main.SetSplashCustom(dlg.FileName)) ApplyLookNow();
            else SetLookMsg("Não consegui ler essa imagem. Tente um PNG ou JPG.");
        }));
        stack.Children.Add(SectionCard(icons));

        // ---- Cores ----
        var colors = Section("Cores", "Escolha uma cor pronta ou digite um código (ex.: #FF4FA3) e toque em Aplicar.");
        colors.Children.Add(ColorRow("COR PRINCIPAL", () => BeautyTheme.Look.Accent1, BeautyTheme.SetAccent1, SwatchAccent));
        colors.Children.Add(ColorRow("COR SECUNDÁRIA", () => BeautyTheme.Look.Accent2, BeautyTheme.SetAccent2, SwatchAccent));
        colors.Children.Add(ColorRow("COR DO FUNDO", () => BeautyTheme.Look.Bg1, BeautyTheme.SetBackground, SwatchBg));
        stack.Children.Add(SectionCard(colors));

        // ---- Fundo ----
        var bg = Section("Fundo", "Céu com estrelas, auroras, degradê, cor lisa ou uma imagem sua.");
        var styles = new[] { "stars", "aurora", "gradient", "plain", "image" };
        Seg? styleSeg = null;
        styleSeg = Segmented(new[] { "✨ Estrelas", "🌌 Auroras", "🎨 Degradê", "⬛ Liso", "🖼 Imagem" },
            Math.Max(0, Array.IndexOf(styles, look.BgStyle)), 104, i =>
            {
                if (styles[i] == "image" && string.IsNullOrEmpty(BeautyTheme.Look.BgImage))
                {
                    if (!PickBackgroundImage())
                        styleSeg?.Select(Math.Max(0, Array.IndexOf(styles, BeautyTheme.Look.BgStyle)));
                    return;
                }
                BeautyTheme.Look.BgStyle = styles[i];
                ApplyLookNow();
            });
        bg.Children.Add(styleSeg.Root);

        var imgRow = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        imgRow.Children.Add(ActionButton("🖼  Escolher imagem…", () => PickBackgroundImage()));
        imgRow.Children.Add(ActionButton("✖  Tirar a imagem", () =>
        {
            BeautyTheme.ClearBackgroundImage();
            ApplyLookNow();
        }));
        bg.Children.Add(imgRow);

        bg.Children.Add(SliderRow("ESCURECER A IMAGEM", 0, 90, 5, look.BgDim,
            v => (int)v + "%", v => BeautyTheme.Look.BgDim = (int)v));
        bg.Children.Add(SliderRow("QUANTIDADE DE ESTRELAS", 0, 300, 10, look.Stars,
            v => ((int)v).ToString(), v => BeautyTheme.Look.Stars = (int)v));

        var shoot = new CheckBox { Style = check, Content = "Estrelas cadentes", IsChecked = look.Shooting, Margin = new Thickness(1, 16, 0, 0) };
        shoot.Click += (_, _) =>
        {
            BeautyTheme.Look.Shooting = shoot.IsChecked == true;
            BeautyTheme.Save();
            UpdateRunning();
        };
        bg.Children.Add(shoot);
        var vig = new CheckBox { Style = check, Content = "Escurecer as bordas (ajuda a ler o texto)", IsChecked = look.Vignette, Margin = new Thickness(1, 10, 0, 0) };
        vig.Click += (_, _) =>
        {
            BeautyTheme.Look.Vignette = vig.IsChecked == true;
            ApplyLookNow();
        };
        bg.Children.Add(vig);
        stack.Children.Add(SectionCard(bg));

        // ---- Vidro e formas ----
        var shape = Section("Vidro e formas", "Transparência dos cartões, cantos, menu lateral e tamanho da interface.");
        shape.Children.Add(SliderRow("TRANSPARÊNCIA DOS CARTÕES", 40, 100, 5, look.Glass,
            v => (int)v + "% opaco", v => BeautyTheme.Look.Glass = (int)v));

        shape.Children.Add(FieldLabel("CANTOS", 14));
        var cornerKeys = new[] { "sharp", "soft", "round" };
        shape.Children.Add(Segmented(new[] { "Retos", "Suaves", "Redondos" },
            Math.Max(0, Array.IndexOf(cornerKeys, look.Corners)), 110, i =>
            {
                BeautyTheme.Look.Corners = cornerKeys[i];
                ApplyLookNow();
            }).Root);

        shape.Children.Add(FieldLabel("MENU (ABAS)", 14));
        var sideKeys = new[] { "top", "wide", "compact" };
        shape.Children.Add(Segmented(new[] { "⬆ Em cima (ícones)", "◧ Lateral larga", "▯ Lateral compacta" },
            Math.Max(0, Array.IndexOf(sideKeys, look.Sidebar)), 150, i =>
            {
                BeautyTheme.Look.Sidebar = sideKeys[i];
                ApplyLookNow();
            }).Root);
        var navLabels = new CheckBox { Style = check, Content = "Mostrar o nome embaixo dos ícones (menu em cima)", IsChecked = look.NavLabels, Margin = new Thickness(1, 12, 0, 0) };
        navLabels.Click += (_, _) =>
        {
            BeautyTheme.Look.NavLabels = navLabels.IsChecked == true;
            ApplyLookNow();
        };
        shape.Children.Add(navLabels);

        shape.Children.Add(SliderRow("TAMANHO DA INTERFACE", 85, 130, 5, look.Zoom,
            v => (int)v + "%", v => BeautyTheme.Look.Zoom = (int)v));
        stack.Children.Add(SectionCard(shape));

        // ---- Letras ----
        var fonts = Section("Letras", "A fonte de todo o launcher. Se ela não existir no seu Windows, vale a padrão.");
        var fontBox = new ComboBox();
        StyleCombo(fontBox, "Fonte");
        fontBox.ItemsSource = BeautyTheme.Fonts.Select(f => new LiteItem(f.Name, f.Family)).ToList();
        fontBox.SelectedIndex = Math.Max(0, Array.FindIndex(BeautyTheme.Fonts, f => f.Family == look.Font));
        fontBox.SelectionChanged += (_, _) =>
        {
            if ((fontBox.SelectedItem as LiteItem)?.Value is string family && family != BeautyTheme.Look.Font)
            {
                BeautyTheme.Look.Font = family;
                ApplyLookNow();
            }
        };
        fonts.Children.Add(fontBox);
        stack.Children.Add(SectionCard(fonts));

        // ---- Movimento ----
        var motion = Section("Movimento", "Velocidade das animações do fundo e suavidade.");
        var speeds = new[] { 0.6, 1.0, 1.6 };
        var speedIdx = 1;
        for (var k = 0; k < speeds.Length; k++)
            if (Math.Abs(speeds[k] - look.Speed) < 0.05) speedIdx = k;
        motion.Children.Add(Segmented(new[] { "🐢 Calmo", "Normal", "🐇 Rápido" }, speedIdx, 120, i =>
        {
            BeautyTheme.Look.Speed = speeds[i];
            ApplyLookNow();
        }).Root);
        var smooth = new CheckBox { Style = check, Content = "Fundo bem suave (60 quadros, gasta mais)", IsChecked = look.Smooth, Margin = new Thickness(1, 16, 0, 0) };
        smooth.Click += (_, _) =>
        {
            BeautyTheme.Look.Smooth = smooth.IsChecked == true;
            ApplyLookNow();
        };
        motion.Children.Add(smooth);
        stack.Children.Add(SectionCard(motion));

        // ---- Compartilhar e restaurar ----
        var share = Section("Compartilhar e restaurar", "Copie o código do seu tema para mandar aos amigos, ou cole o de alguém.");
        var shareRow = new WrapPanel();
        shareRow.Children.Add(ActionButton("📋  Copiar código do tema", () =>
        {
            try
            {
                Clipboard.SetText(BeautyTheme.Export());
                SetLookMsg("Código copiado! Agora é só mandar para um amigo.");
            }
            catch { SetLookMsg("Não consegui copiar. Tente de novo."); }
        }));
        shareRow.Children.Add(ActionButton("📥  Colar código de tema", () =>
        {
            string? text = null;
            try { text = Clipboard.GetText(); }
            catch { /* área de transferência ocupada */ }

            if (BeautyTheme.TryImport(text)) ApplyLookNow();
            else SetLookMsg("Esse código não parece um tema do Moonlight.");
        }));
        shareRow.Children.Add(ActionButton("↺  Voltar ao padrão", () =>
        {
            BeautyTheme.ResetAll();
            ApplyLookNow();
        }));
        share.Children.Add(shareRow);
        _lookMsg = Txt("", 12.5, SoftC, null, true);
        _lookMsg.Margin = new Thickness(2, 2, 0, 0);
        share.Children.Add(_lookMsg);
        stack.Children.Add(SectionCard(share));

        _visualScroll = Scroll(stack);
        return _visualScroll;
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
