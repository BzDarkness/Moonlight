using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace MoonlightLauncher;

/// <summary>
/// Abas novas do modo Beautiful: as telas do modo completo (Skins e criador, Biblioteca de mods, Conversas,
/// Golden Moon) encaixadas aqui, a aba Perfil (foto e banner, GIF só com Golden Moon) e o cartão de perfil do topo.
/// </summary>
public sealed partial class BeautifulWindow
{
    private const string Gold = "#F5C542";

    private StackPanel? _topNames;
    private StackPanel? _chipWho;
    private TextBlock? _goldenBadge;
    private TextBlock? _profTitle;
    private TextBlock? _profBioLabel;
    private TextBlock? _profMsg;
    private TextBox? _profName;
    private TextBox? _profBio;
    private WrapPanel? _profChips;
    private readonly List<(Border Holder, double Size)> _avatarHolders = new();
    private readonly List<(Border Holder, int Decode)> _bannerHolders = new();

    // =====================================================================
    //  Navegação por nome (usada pela janela grande: "ir para Golden Moon", "voltar" etc.)
    // =====================================================================

    internal void NavigateTag(string tag)
    {
        tag = tag switch
        {
            "Play" => "Home",
            "Folders" => "Home",
            _ => tag
        };

        if (tag == "Accounts")
        {
            OpenAccounts();
            return;
        }

        // Telas que moram dentro de um grupo (Explorar/Biblioteca, Perfil/Golden Moon, Ajustes/Visual): abre o grupo na parte certa.
        if (_subHome.TryGetValue(tag, out var home))
        {
            var gi = _nav.FindIndex(n => n.Tag == home.Group);
            if (gi >= 0)
            {
                _nav[gi].SelectSub?.Invoke(home.Index, _currentIndex == gi);
                Navigate(gi);
            }
            return;
        }

        var i = _nav.FindIndex(n => n.Tag == tag);
        if (i >= 0) Navigate(i);
    }

    private void UpdateTopCompact()
    {
        var compact = ActualWidth < 1260;
        if (_topNames != null) _topNames.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        if (_chipWho != null) _chipWho.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }

    // =====================================================================
    //  Telas do modo completo encaixadas
    // =====================================================================

    private FrameworkElement BuildHosted(string tag)
    {
        // A tela foi feita para a janela grande e usa os estilos dela: levamos os recursos junto, só para esta tela
        // (assim os botões e as caixas das outras abas do Beautiful não mudam de cara).
        var wrap = new Border { Background = Brushes.Transparent };
        try { wrap.Resources.MergedDictionaries.Add(_main.Resources); }
        catch (Exception ex) { LauncherLog.Write("Beautiful: não consegui levar os estilos para a tela " + tag, ex); }

        wrap.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, _main.Foreground);
        wrap.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, _main.FontFamily);

        var page = _main.BeautyLendPage(tag, this);
        if (page != null)
        {
            wrap.Child = page;
        }
        else
        {
            wrap.Child = new TextBlock
            {
                Text = "Esta tela não está disponível.",
                Foreground = Brushes.White,
                Margin = new Thickness(20)
            };
        }
        return wrap;
    }

    // =====================================================================
    //  Perfil: nome, foto, banner
    // =====================================================================

    private string ProfileName()
    {
        var n = BeautyProfile.Data.DisplayName.Trim();
        return n.Length > 0 ? n : _main.LiteActiveAccount?.Name ?? "Sem conta";
    }

    private string ProfileInitial()
    {
        var n = ProfileName();
        return n.Length == 0 ? "?" : n.Substring(0, 1).ToUpperInvariant();
    }

    private string AccountLine() => _main.LiteActiveAccount?.TypeLabel ?? "toque para entrar";

    private void FillAvatar(Border holder, double size)
    {
        var media = BeautyProfile.CreateMedia(BeautyProfile.AvatarPath, _main.BeautyGoldenActive, Stretch.UniformToFill, (int)(size * 3));
        holder.Child = media ?? new TextBlock
        {
            Text = ProfileInitial(),
            FontSize = size * 0.42,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private Border MakeAvatar(double size, bool register)
    {
        var holder = new Border
        {
            Width = size,
            Height = size,
            Clip = new EllipseGeometry(new Rect(0, 0, size, size)),
            Background = BeautyTheme.GradDiag
        };
        FillAvatar(holder, size);
        if (register) _avatarHolders.Add((holder, size));
        return holder;
    }

    private void FillBanner(Border holder, int decode)
    {
        holder.Child = BeautyProfile.CreateMedia(BeautyProfile.BannerPath, _main.BeautyGoldenActive, Stretch.UniformToFill, decode);
    }

    private Border MakeBanner(double height, CornerRadius corners, int decode, bool register)
    {
        var holder = new Border
        {
            Height = height,
            CornerRadius = corners,
            ClipToBounds = true,
            Background = BeautyTheme.GradDiag
        };
        FillBanner(holder, decode);
        if (register) _bannerHolders.Add((holder, decode));
        return holder;
    }

    private static Brush RingBrush()
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        b.GradientStops.Add(new GradientStop(BeautyTheme.C(BeautyTheme.A1), 0));
        b.GradientStops.Add(new GradientStop(BeautyTheme.C(BeautyTheme.A2), 0.5));
        b.GradientStops.Add(new GradientStop(BeautyTheme.C(BeautyTheme.A1), 1));
        return b;
    }

    /// <summary>Atualiza tudo que mostra o perfil (topo, aba Perfil) depois de mudar foto, banner, nome ou conta.</summary>
    internal void RefreshProfileUi()
    {
        var golden = _main.BeautyGoldenActive;

        foreach (var (holder, size) in _avatarHolders) FillAvatar(holder, size);
        foreach (var (holder, decode) in _bannerHolders) FillBanner(holder, decode);

        _chipName.Text = ProfileName();
        _chipType.Text = golden ? "Golden Moon 👑" : AccountLine();
        _chipType.Foreground = B(golden ? Gold : MutedC);
        _chipInitial.Text = ProfileInitial();
        if (_goldenBadge != null) _goldenBadge.Visibility = golden ? Visibility.Visible : Visibility.Collapsed;

        if (_profTitle != null) _profTitle.Text = ProfileName();
        if (_profBioLabel != null)
        {
            var bio = BeautyProfile.Data.Bio.Trim();
            _profBioLabel.Text = bio.Length > 0 ? bio : "Escreva uma frase sobre você aí embaixo ✨";
            _profBioLabel.Opacity = bio.Length > 0 ? 1 : 0.55;
        }
        if (_profChips != null) FillProfileChips(_profChips);
    }

    private void FillProfileChips(WrapPanel panel)
    {
        panel.Children.Clear();
        panel.Children.Add(MiniChip("🌙  " + AccountLine(), "#26FFFFFF", "#FFFFFF"));
        panel.Children.Add(MiniChip("🎮  " + MainWindow.LiteLoaderTitle(_main.LiteLoader) + " · " + (_main.LiteSelectedVersion ?? "sem versão"), "#26FFFFFF", "#FFFFFF"));
        if (_main.BeautyGoldenActive) panel.Children.Add(MiniChip("👑  Golden Moon", "#33F5C542", Gold));
    }

    private static Border MiniChip(string text, string bg, string fg) => new()
    {
        Padding = new Thickness(12, 5, 12, 5),
        Margin = new Thickness(0, 0, 8, 6),
        CornerRadius = new CornerRadius(14),
        Background = B(bg),
        Child = Txt(text, 12, fg, FontWeights.SemiBold)
    };

    // ---------------------------------------------------------------------
    //  Cartão do topo (substitui o quadradinho da conta)
    // ---------------------------------------------------------------------

    private Button BuildProfileChip()
    {
        var golden = _main.BeautyGoldenActive;

        var ring = new Ellipse
        {
            Width = 48,
            Height = 48,
            Stroke = RingBrush(),
            StrokeThickness = 2.5,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new RotateTransform(0)
        };
        ring.RenderTransform.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(7)) { RepeatBehavior = RepeatBehavior.Forever });

        var avatar = MakeAvatar(38, true);
        avatar.HorizontalAlignment = HorizontalAlignment.Center;
        avatar.VerticalAlignment = VerticalAlignment.Center;

        var online = new Ellipse
        {
            Width = 12,
            Height = 12,
            Fill = B("#34D399"),
            Stroke = B("#FF14162C"),
            StrokeThickness = 2.5,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom
        };

        _goldenBadge = new TextBlock
        {
            Text = "👑",
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -5, -5, 0),
            Visibility = golden ? Visibility.Visible : Visibility.Collapsed
        };

        var face = new Grid { Width = 48, Height = 48, Margin = new Thickness(0, 0, 10, 0) };
        face.Children.Add(ring);
        face.Children.Add(avatar);
        face.Children.Add(online);
        face.Children.Add(_goldenBadge);

        _chipName.FontSize = 13.5;
        _chipName.FontWeight = FontWeights.Bold;
        _chipName.Foreground = Brushes.White;
        _chipName.TextTrimming = TextTrimming.CharacterEllipsis;
        _chipName.MaxWidth = 120;
        _chipType.FontSize = 10.5;
        _chipType.FontWeight = FontWeights.SemiBold;

        _chipWho = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _chipWho.Children.Add(_chipName);
        _chipWho.Children.Add(_chipType);

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(face);
        row.Children.Add(_chipWho);

        var chip = new Button
        {
            Height = 58,
            Padding = new Thickness(8, 0, 14, 0),
            Style = NavStyle("Left"),
            Content = row,
            HorizontalAlignment = HorizontalAlignment.Right,
            ToolTip = "Seu perfil"
        };
        chip.Click += (_, _) => ShowProfileFlyout(chip);
        RefreshProfileUi();
        return chip;
    }

    // ---------------------------------------------------------------------
    //  Cartão de perfil que abre ao clicar no topo
    // ---------------------------------------------------------------------

    private void ShowProfileFlyout(FrameworkElement anchor)
    {
        const double W = 320;
        var golden = _main.BeautyGoldenActive;
        var data = BeautyProfile.Data;

        var banner = MakeBanner(104, new CornerRadius(BeautyTheme.R(20), BeautyTheme.R(20), 0, 0), 640, false);

        var avatarWrap = new Grid { Width = 86, Height = 86, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(20, -43, 0, 0) };
        avatarWrap.Children.Add(new Ellipse { Fill = B("#FF14162C") });
        avatarWrap.Children.Add(new Ellipse { Stroke = RingBrush(), StrokeThickness = 3.5 });
        var av = MakeAvatar(74, false);
        av.HorizontalAlignment = HorizontalAlignment.Center;
        av.VerticalAlignment = VerticalAlignment.Center;
        avatarWrap.Children.Add(av);

        var body = new StackPanel { Margin = new Thickness(20, 8, 20, 18) };
        body.Children.Add(Txt(ProfileName(), 20, "#FFFFFF", FontWeights.Bold));
        body.Children.Add(Txt(golden ? "👑 Golden Moon · " + AccountLine() : AccountLine(), 12, golden ? Gold : MutedC, FontWeights.SemiBold));

        var bio = data.Bio.Trim();
        if (bio.Length > 0)
        {
            var bioText = Txt(bio, 12.5, SoftC, wrap: true);
            bioText.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(bioText);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
        var popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            HorizontalOffset = anchor.ActualWidth - W - 24,
            VerticalOffset = 4
        };

        var edit = new Button
        {
            Content = "✏  Editar perfil",
            Height = 38,
            Padding = new Thickness(16, 0, 16, 0),
            Margin = new Thickness(0, 0, 8, 0),
            Style = BeautyTheme.AccentButton("11", "14")
        };
        edit.Click += (_, _) =>
        {
            popup.IsOpen = false;
            NavigateTag("Profile");
        };
        var swap = new Button
        {
            Content = "Trocar conta",
            Height = 38,
            Padding = new Thickness(14, 0, 14, 0),
            Style = BeautyTheme.GlassButton("11")
        };
        swap.Click += (_, _) =>
        {
            popup.IsOpen = false;
            OpenAccounts();
        };
        buttons.Children.Add(edit);
        buttons.Children.Add(swap);
        body.Children.Add(buttons);

        var stack = new StackPanel();
        stack.Children.Add(banner);
        stack.Children.Add(avatarWrap);
        stack.Children.Add(body);

        popup.Child = new Border
        {
            Width = W + 24,
            Padding = new Thickness(12, 6, 12, 18),
            Background = Brushes.Transparent,
            Child = new Border
            {
                CornerRadius = new CornerRadius(BeautyTheme.R(20)),
                BorderThickness = new Thickness(1),
                BorderBrush = B("#44FFFFFF"),
                Background = B("#F2131530"),
                ClipToBounds = true,
                Child = stack,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Opacity = 0.5, Color = Colors.Black }
            }
        };
        popup.IsOpen = true;
    }

    // ---------------------------------------------------------------------
    //  Aba Perfil
    // ---------------------------------------------------------------------

    private FrameworkElement BuildProfile()
    {
        var golden = _main.BeautyGoldenActive;

        var stack = new StackPanel();
        stack.Children.Add(Header("Perfil", "Seu cartão no Moonlight: foto, banner e uma frase sobre você."));

        // ---- Cartão grande ----
        var cardBody = new StackPanel();
        cardBody.Children.Add(MakeBanner(210, new CornerRadius(Math.Max(0, BeautyTheme.R(20) - 1), Math.Max(0, BeautyTheme.R(20) - 1), 0, 0), 1100, true));

        var head = new Grid { Margin = new Thickness(30, -64, 30, 22) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var avatarWrap = new Grid { Width = 134, Height = 134, VerticalAlignment = VerticalAlignment.Top };
        avatarWrap.Children.Add(new Ellipse { Fill = B("#FF14162C") });
        avatarWrap.Children.Add(new Ellipse { Stroke = RingBrush(), StrokeThickness = 5 });
        var big = MakeAvatar(118, true);
        big.HorizontalAlignment = HorizontalAlignment.Center;
        big.VerticalAlignment = VerticalAlignment.Center;
        avatarWrap.Children.Add(big);
        head.Children.Add(avatarWrap);

        var info = new StackPanel { Margin = new Thickness(22, 72, 0, 0) };
        _profTitle = Txt(ProfileName(), 28, "#FFFFFF", FontWeights.Bold);
        _profTitle.TextTrimming = TextTrimming.CharacterEllipsis;
        info.Children.Add(_profTitle);
        _profBioLabel = Txt("", 13.5, SoftC, wrap: true);
        _profBioLabel.Margin = new Thickness(0, 4, 0, 10);
        info.Children.Add(_profBioLabel);
        _profChips = new WrapPanel();
        info.Children.Add(_profChips);
        Grid.SetColumn(info, 1);
        head.Children.Add(info);
        cardBody.Children.Add(head);

        var profileCard = Card(cardBody, 0, 20);
        profileCard.Margin = new Thickness(0, 0, 0, 16);
        stack.Children.Add(profileCard);

        // ---- Editar ----
        var edit = new StackPanel();
        edit.Children.Add(Txt("Editar perfil", 17, "#FFFFFF", FontWeights.Bold));

        edit.Children.Add(FieldLabel("NOME DE EXIBIÇÃO", 14));
        var nameField = Field(out var nameBox, "Como você quer aparecer", 360);
        nameBox.MaxLength = BeautyProfile.MaxNameLength;
        nameBox.Text = BeautyProfile.Data.DisplayName;
        _profName = nameBox;
        nameField.HorizontalAlignment = HorizontalAlignment.Left;
        edit.Children.Add(nameField);

        edit.Children.Add(FieldLabel("SOBRE MIM", 14));
        var bioField = Field(out var bioBox, "Uma frase sobre você (até 140 letras)", 520);
        bioBox.MaxLength = BeautyProfile.MaxBioLength;
        bioBox.Text = BeautyProfile.Data.Bio;
        _profBio = bioBox;
        bioField.HorizontalAlignment = HorizontalAlignment.Left;
        edit.Children.Add(bioField);

        void SaveText()
        {
            BeautyProfile.Data.DisplayName = nameBox.Text.Trim();
            BeautyProfile.Data.Bio = bioBox.Text.Trim();
            BeautyProfile.Save();
            RefreshProfileUi();
        }
        foreach (var tb in new[] { nameBox, bioBox })
        {
            tb.LostKeyboardFocus += (_, _) => SaveText();
            tb.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { SaveText(); Keyboard.ClearFocus(); }
            };
        }

        edit.Children.Add(FieldLabel("FOTO E BANNER", 18));
        var buttons = new WrapPanel();
        Button Act(string text, Action act)
        {
            var b = ActionButton(text, act);
            b.Margin = new Thickness(0, 0, 10, 10);
            return b;
        }
        buttons.Children.Add(Act("📷  Trocar foto", () => PickProfileMedia("avatar")));
        buttons.Children.Add(Act("🖼  Trocar banner", () => PickProfileMedia("banner")));
        buttons.Children.Add(Act("✖  Tirar foto", () =>
        {
            BeautyProfile.Clear("avatar");
            RefreshProfileUi();
        }));
        buttons.Children.Add(Act("✖  Tirar banner", () =>
        {
            BeautyProfile.Clear("banner");
            RefreshProfileUi();
        }));
        edit.Children.Add(buttons);

        _profMsg = Txt("", 12.5, "#FCA5A5", wrap: true);
        _profMsg.Margin = new Thickness(0, 0, 0, 6);
        edit.Children.Add(_profMsg);

        // Aviso do GIF
        var noteStack = new StackPanel();
        noteStack.Children.Add(Txt(golden
                ? "👑 Golden Moon ativo: sua foto e seu banner podem ser GIFs animados!"
                : "🔒 GIF animado é um benefício do Golden Moon. Sem ele, use PNG, JPG ou BMP.",
            13, golden ? Gold : "#FFFFFF", FontWeights.SemiBold, true));
        if (!golden)
        {
            var go = new Button
            {
                Content = "👑  Conhecer o Golden Moon",
                Height = 38,
                Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(0, 10, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Style = BeautyTheme.AccentButton("11", "14")
            };
            go.Click += (_, _) => NavigateTag("Golden");
            noteStack.Children.Add(go);
        }
        edit.Children.Add(new Border
        {
            Margin = new Thickness(0, 4, 0, 0),
            Padding = new Thickness(16, 14, 16, 14),
            CornerRadius = new CornerRadius(BeautyTheme.R(14)),
            Background = B(golden ? "#22F5C542" : "#16FFFFFF"),
            BorderBrush = B(golden ? "#66F5C542" : "#26FFFFFF"),
            BorderThickness = new Thickness(1),
            Child = noteStack
        });

        stack.Children.Add(Card(edit, 24, 20));

        RefreshProfileUi();
        return Scroll(stack);
    }

    private void PickProfileMedia(string kind)
    {
        var golden = _main.BeautyGoldenActive;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = kind == "avatar" ? "Escolha a sua foto" : "Escolha o banner",
            Filter = golden
                ? "Imagens e GIFs (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif"
                : "Imagens (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dlg.ShowDialog(this) != true) return;

        if (BeautyProfile.Import(kind, dlg.FileName, golden, out var error))
        {
            if (_profMsg != null) _profMsg.Text = "";
            RefreshProfileUi();
        }
        else if (_profMsg != null)
        {
            _profMsg.Text = error;
        }
    }
}
