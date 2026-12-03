using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using IOPath = System.IO.Path;

namespace MoonlightLauncher;

/// <summary>Um tema pronto do modo Beautiful (cores do degradê do fundo, das luzes e dos botões).</summary>
internal sealed record BeautyPreset(string Key, string Name, string Emoji, string A1, string A2,
    string Bg0, string Bg1, string Bg2, string OrbA, string OrbB);

/// <summary>
/// O visual do modo Beautiful escolhido pelo jogador. Fica em %AppData%\MoonlightLauncher\beautiful-look.json
/// (separado do settings.json, então nunca atrapalha o resto do launcher). Valores ruins viram o padrão.
/// </summary>
internal sealed class BeautyLook
{
    public string Preset { get; set; } = "lua";

    // Cores
    public string Accent1 { get; set; } = "#F0609E";   // cor principal (botões, destaques)
    public string Accent2 { get; set; } = "#9B5CF0";   // cor secundária (fim do degradê)
    public string Bg0 { get; set; } = "#0B0D24";       // fundo: topo
    public string Bg1 { get; set; } = "#07091A";       // fundo: meio
    public string Bg2 { get; set; } = "#100822";       // fundo: base
    public string OrbA { get; set; } = "#5B3FD0";      // luzes que andam no fundo
    public string OrbB { get; set; } = "#C2368E";

    // Fundo
    public string BgStyle { get; set; } = "stars";     // stars | aurora | gradient | plain | image
    public string BgImage { get; set; } = "";          // imagem do jogador (cópia guardada em AppData)
    public int BgDim { get; set; } = 45;               // quanto escurecer a imagem (0 a 90)
    public int Stars { get; set; } = 90;               // quantidade de estrelas (0 a 300)
    public bool Shooting { get; set; } = true;         // estrelas cadentes
    public bool Vignette { get; set; } = true;         // bordas mais escuras (ajuda a ler o texto)

    // Vidro, formas e tamanho
    public int Glass { get; set; } = 100;              // opacidade dos cartões (40 a 100)
    public string Corners { get; set; } = "soft";      // sharp | soft | round
    public string Sidebar { get; set; } = "top";       // top (abas em cima, só ícones) | wide | compact
    public bool NavLabels { get; set; }                // menu em cima: mostra o nome embaixo de cada ícone
    public List<string> RecentColors { get; set; } = new();   // últimas cores escolhidas no seletor (até 5)
    public int Zoom { get; set; } = 100;               // tamanho da interface em % (85 a 130)
    public string Font { get; set; } = "Segoe UI Variable Display, Segoe UI";

    // Movimento
    public double Speed { get; set; } = 1.0;           // velocidade das animações do fundo
    public bool Smooth { get; set; }                   // false = fundo a 30 quadros (econômico); true = 60 quadros
}

/// <summary>
/// Motor de aparência do modo Beautiful: guarda o visual, calcula as cores derivadas, entrega pincéis congelados
/// (baratos e compartilhados) e estilos prontos já pintados com as cores escolhidas.
/// </summary>
internal static class BeautyTheme
{
    public static readonly BeautyPreset[] Presets =
    {
        new("lua", "Lua Rosa", "🌙", "#F0609E", "#9B5CF0", "#0B0D24", "#07091A", "#100822", "#5B3FD0", "#C2368E"),
        new("oceano", "Oceano", "🌊", "#22D3EE", "#3B82F6", "#06142B", "#040D1F", "#071A33", "#1D4ED8", "#0891B2"),
        new("aurora", "Aurora", "🌌", "#5EEAD4", "#A78BFA", "#07142A", "#050B1C", "#0B1030", "#0D9488", "#6D28D9"),
        new("floresta", "Floresta", "🌲", "#34D399", "#84CC16", "#06190F", "#04100A", "#0A1F12", "#059669", "#65A30D"),
        new("minecraft", "Creeper", "🟩", "#5FBF3F", "#8B5A2B", "#0F1A0C", "#0A1208", "#17120B", "#2F7A1F", "#7A4A1F"),
        new("sol", "Pôr do sol", "🌇", "#FB923C", "#F43F5E", "#1F0A12", "#140810", "#240C10", "#C2410C", "#BE123C"),
        new("sakura", "Sakura", "🌸", "#F9A8D4", "#C084FC", "#1F1030", "#160A24", "#241036", "#DB2777", "#9333EA"),
        new("neon", "Neon", "⚡", "#00F5D4", "#F72585", "#0A0014", "#05000D", "#12001F", "#7209B7", "#00B4D8"),
        new("sangue", "Sangue", "🩸", "#EF4444", "#B91C1C", "#1A0708", "#0F0405", "#200A0B", "#991B1B", "#7F1D1D"),
        new("ambar", "Âmbar", "🍯", "#FBBF24", "#F59E0B", "#1A1405", "#0F0B03", "#211706", "#B45309", "#92400E"),
        new("grafite", "Grafite", "🖤", "#E5E7EB", "#9CA3AF", "#111214", "#0A0B0C", "#17181B", "#3F3F46", "#52525B"),
    };

    public static readonly (string Name, string Family)[] Fonts =
    {
        ("Padrão (Segoe UI)", "Segoe UI Variable Display, Segoe UI"),
        ("Moderna (Bahnschrift)", "Bahnschrift, Segoe UI"),
        ("Limpa (Calibri)", "Calibri, Segoe UI"),
        ("Redonda (Trebuchet)", "Trebuchet MS, Segoe UI"),
        ("Clássica (Georgia)", "Georgia, Segoe UI"),
        ("Elegante (Palatino)", "Palatino Linotype, Georgia"),
        ("Código (Cascadia)", "Cascadia Code, Consolas, Segoe UI"),
        ("Divertida (Comic Sans)", "Comic Sans MS, Segoe UI"),
    };

    private static readonly string FilePath = IOPath.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher", "beautiful-look.json");

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly Regex HexRx = new("^#?([0-9a-fA-F]{6})$", RegexOptions.Compiled);
    private static readonly Dictionary<string, Style> StyleCache = new();

    public static BeautyLook Look { get; private set; } = new();

    /// <summary>Já leu o arquivo do visual (acontece uma vez, quando a primeira janela Beautiful abre).</summary>
    public static bool Loaded { get; private set; }

    // ---------- Cores derivadas ----------
    public static string A1 => Look.Accent1;
    public static string A2 => Look.Accent2;
    /// <summary>Versão mais clara da cor principal: rótulos, ícones e bordas em destaque.</summary>
    public static string Hi { get; private set; } = "#F16FA7";
    /// <summary>Versão ainda mais clara: subtítulos.</summary>
    public static string Sub { get; private set; } = "#F69CC3";
    public static double RadiusScale { get; private set; } = 1;

    // ---------- Pincéis congelados (compartilhados por todos os cartões) ----------
    public static Brush CardBg { get; private set; } = Brushes.Transparent;
    public static Brush CardBorder { get; private set; } = Brushes.Transparent;
    public static Brush PanelBg { get; private set; } = Brushes.Transparent;
    public static Brush PanelBorder { get; private set; } = Brushes.Transparent;
    public static Brush PillBg { get; private set; } = Brushes.Transparent;
    public static Brush PillBorder { get; private set; } = Brushes.Transparent;
    public static Brush SelBg { get; private set; } = Brushes.Transparent;
    public static Brush Grad { get; private set; } = Brushes.Transparent;      // A1 → A2, da esquerda para a direita
    public static Brush GradDiag { get; private set; } = Brushes.Transparent;  // A1 → A2, na diagonal
    public static Brush GradVert { get; private set; } = Brushes.Transparent;  // A1 → A2, de cima para baixo

    public static event Action? Changed;

    // =====================================================================
    //  Ler, gravar e conferir
    // =====================================================================

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Look = JsonSerializer.Deserialize<BeautyLook>(File.ReadAllText(FilePath)) ?? new BeautyLook();
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Visual do modo Beautiful: arquivo ruim (volta para o padrão)", ex);
            Look = new BeautyLook();
        }

        Normalize();
        Refresh();
        Loaded = true;
    }

    /// <summary>Confere tudo, recalcula as cores derivadas e grava em disco. Chame depois de mudar o <see cref="Look"/>.</summary>
    public static void Commit()
    {
        Normalize();
        Refresh();
        Save();
        Changed?.Invoke();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(IOPath.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Look, Json));
        }
        catch { /* não é crítico */ }
    }

    private static void Normalize()
    {
        var d = new BeautyLook();
        var l = Look;

        string Hex(string? v, string fallback) => TryHex(v, out var h) ? h : fallback;
        l.Accent1 = Hex(l.Accent1, d.Accent1);
        l.Accent2 = Hex(l.Accent2, d.Accent2);
        l.Bg0 = Hex(l.Bg0, d.Bg0);
        l.Bg1 = Hex(l.Bg1, d.Bg1);
        l.Bg2 = Hex(l.Bg2, d.Bg2);
        l.OrbA = Hex(l.OrbA, d.OrbA);
        l.OrbB = Hex(l.OrbB, d.OrbB);

        l.Preset = string.IsNullOrWhiteSpace(l.Preset) ? "custom" : l.Preset;
        l.BgImage ??= "";
        l.BgStyle = l.BgStyle is "stars" or "aurora" or "gradient" or "plain" or "image" ? l.BgStyle : "stars";
        if (l.BgStyle == "image" && (l.BgImage.Length == 0 || !File.Exists(l.BgImage))) l.BgStyle = "stars";

        l.BgDim = Math.Clamp(l.BgDim, 0, 90);
        l.Stars = Math.Clamp(l.Stars, 0, 300);
        l.Glass = Math.Clamp(l.Glass, 40, 100);
        l.Zoom = Math.Clamp(l.Zoom, 85, 130);
        l.Speed = double.IsNaN(l.Speed) ? 1 : Math.Clamp(l.Speed, 0.3, 3);
        l.Corners = l.Corners is "sharp" or "soft" or "round" ? l.Corners : "soft";
        l.Sidebar = l.Sidebar is "top" or "wide" or "compact" ? l.Sidebar : "top";
        l.RecentColors ??= new List<string>();
        l.RecentColors = l.RecentColors.Where(c => TryHex(c, out _)).Take(5).ToList();

        if (string.IsNullOrWhiteSpace(l.Font) || !Fonts.Any(f => f.Family == l.Font)) l.Font = d.Font;
    }

    /// <summary>Recalcula cores derivadas, pincéis e estilos a partir do <see cref="Look"/>.</summary>
    private static void Refresh()
    {
        var l = Look;
        StyleCache.Clear();

        Hi = Mix(l.Accent1, "#FFFFFF", 0.10);
        Sub = Mix(l.Accent1, "#FFFFFF", 0.38);
        RadiusScale = l.Corners == "sharp" ? 0.35 : l.Corners == "round" ? 1.5 : 1.0;

        var g = l.Glass / 100.0;
        byte A(int a) => (byte)Math.Clamp((int)Math.Round(a * g), 0, 255);

        var cardTop = C(Mix(l.Bg0, l.Accent2, 0.16));
        var cardBot = C(Mix(l.Bg1, l.Accent2, 0.08));
        CardBg = Frozen(new LinearGradientBrush(
            Color.FromArgb(A(0xC8), cardTop.R, cardTop.G, cardTop.B),
            Color.FromArgb(A(0xB4), cardBot.R, cardBot.G, cardBot.B), 90));

        var edge = C(Mix(l.Accent1, "#FFFFFF", 0.40));
        CardBorder = Frozen(new LinearGradientBrush(
            Color.FromArgb(0x5A, edge.R, edge.G, edge.B), Color.FromArgb(0x22, 255, 255, 255), 90));
        PanelBorder = Frozen(new LinearGradientBrush(
            Color.FromArgb(0x60, edge.R, edge.G, edge.B), Color.FromArgb(0x22, 255, 255, 255), 90));

        var panTop = C(Mix(l.Bg0, l.Accent2, 0.12));
        var panBot = C(Mix(l.Bg1, l.Accent2, 0.05));
        PanelBg = Frozen(new LinearGradientBrush(
            Color.FromArgb(A(0xD2), panTop.R, panTop.G, panTop.B),
            Color.FromArgb(A(0xC8), panBot.R, panBot.G, panBot.B), 90));

        var a1 = C(l.Accent1);
        var a2 = C(l.Accent2);
        PillBg = Frozen(new LinearGradientBrush(
            Color.FromArgb(0x55, a1.R, a1.G, a1.B), Color.FromArgb(0x40, a2.R, a2.G, a2.B), 0));
        var pe = C(Mix(l.Accent1, "#FFFFFF", 0.30));
        PillBorder = Frozen(new SolidColorBrush(Color.FromArgb(0x77, pe.R, pe.G, pe.B)));
        SelBg = Frozen(new LinearGradientBrush(
            Color.FromArgb(0x66, a1.R, a1.G, a1.B), Color.FromArgb(0x50, a2.R, a2.G, a2.B), 45));
        Grad = Frozen(new LinearGradientBrush(a1, a2, 0));
        GradDiag = Frozen(new LinearGradientBrush(a1, a2, 45));
        GradVert = Frozen(new LinearGradientBrush(a1, a2, 90));
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    // =====================================================================
    //  Cores
    // =====================================================================

    public static bool TryHex(string? text, out string hex)
    {
        hex = "";
        if (string.IsNullOrWhiteSpace(text)) return false;
        var m = HexRx.Match(text.Trim());
        if (!m.Success) return false;
        hex = "#" + m.Groups[1].Value.ToUpperInvariant();
        return true;
    }

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    /// <summary>Mistura duas cores: t = 0 devolve a primeira, t = 1 devolve a segunda.</summary>
    public static string Mix(string hex, string withHex, double t)
    {
        var a = C(hex);
        var b = C(withHex);
        byte L(byte x, byte y) => (byte)Math.Clamp((int)Math.Round(x + (y - x) * t), 0, 255);
        return "#" + L(a.R, b.R).ToString("X2") + L(a.G, b.G).ToString("X2") + L(a.B, b.B).ToString("X2");
    }

    /// <summary>Raio de canto já ajustado ao gosto do jogador (retos, suaves ou redondos).</summary>
    public static double R(double radius) => radius * RadiusScale;

    public static string RStr(double radius) => Math.Round(radius * RadiusScale, 1).ToString(CultureInfo.InvariantCulture);

    // =====================================================================
    //  Mudar o visual (cada método só mexe no Look; depois chame Commit)
    // =====================================================================

    public static void ApplyPreset(string key)
    {
        var p = Presets.FirstOrDefault(x => x.Key == key);
        if (p == null) return;

        var l = Look;
        l.Preset = p.Key;
        l.Accent1 = p.A1;
        l.Accent2 = p.A2;
        l.Bg0 = p.Bg0;
        l.Bg1 = p.Bg1;
        l.Bg2 = p.Bg2;
        l.OrbA = p.OrbA;
        l.OrbB = p.OrbB;
    }

    public static void SetAccent1(string hex)
    {
        Look.Accent1 = hex;
        Look.OrbB = Mix(hex, "#000000", 0.25);
        Look.Preset = "custom";
    }

    public static void SetAccent2(string hex)
    {
        Look.Accent2 = hex;
        Look.OrbA = Mix(hex, "#000000", 0.25);
        Look.Preset = "custom";
    }

    /// <summary>Muda a cor de fundo: o degradê do céu é montado em volta dela.</summary>
    public static void SetBackground(string hex)
    {
        Look.Bg1 = hex;
        Look.Bg0 = Mix(hex, Look.Accent2, 0.10);
        Look.Bg2 = Mix(hex, Look.Accent1, 0.08);
        Look.Preset = "custom";
    }

    public static void ResetAll()
    {
        var keepImage = Look.BgImage;
        Look = new BeautyLook { BgImage = keepImage };
    }

    // =====================================================================
    //  Imagem de fundo
    // =====================================================================

    private static string Folder => IOPath.GetDirectoryName(FilePath)!;

    public static bool SetBackgroundImage(string sourcePath, out string error)
    {
        error = "";
        try
        {
            var ext = IOPath.GetExtension(sourcePath).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".bmp"))
            {
                error = "Use uma imagem PNG, JPG ou BMP.";
                return false;
            }

            Directory.CreateDirectory(Folder);
            // Nome novo a cada troca: o WPF pode ainda estar segurando o arquivo anterior.
            var dest = IOPath.Combine(Folder, "beautiful-bg-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ext);
            File.Copy(sourcePath, dest, true);
            DeleteBackgroundFiles(dest);

            Look.BgImage = dest;
            Look.BgStyle = "image";
            return true;
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Beautiful: não consegui usar a imagem de fundo", ex);
            error = "Não consegui usar essa imagem.";
            return false;
        }
    }

    public static void ClearBackgroundImage()
    {
        DeleteBackgroundFiles(null);
        Look.BgImage = "";
        if (Look.BgStyle == "image") Look.BgStyle = "stars";
    }

    private static void DeleteBackgroundFiles(string? keep)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(Folder, "beautiful-bg-*"))
            {
                if (keep != null && string.Equals(f, keep, StringComparison.OrdinalIgnoreCase)) continue;
                try { File.Delete(f); } catch { /* em uso: fica para a próxima */ }
            }
        }
        catch { /* pasta não existe */ }
    }

    // =====================================================================
    //  Código do tema (para mandar para os amigos)
    // =====================================================================

    public static string Export()
    {
        var copy = JsonSerializer.Deserialize<BeautyLook>(JsonSerializer.Serialize(Look)) ?? new BeautyLook();
        copy.BgImage = "";                                   // a imagem é só deste PC
        if (copy.BgStyle == "image") copy.BgStyle = "stars";
        var json = JsonSerializer.Serialize(copy);
        return "MLB1:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    public static bool TryImport(string? code)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(code)) return false;
            var text = code.Trim();
            if (!text.StartsWith("MLB1:", StringComparison.Ordinal)) return false;

            var json = Encoding.UTF8.GetString(Convert.FromBase64String(text.Substring(5)));
            var imported = JsonSerializer.Deserialize<BeautyLook>(json);
            if (imported == null) return false;

            imported.BgImage = Look.BgImage;                 // continua com a imagem que já era sua
            Look = imported;
            Normalize();
            return true;
        }
        catch
        {
            return false;
        }
    }

    // =====================================================================
    //  Estilos prontos, pintados com as cores escolhidas
    // =====================================================================

    public static Style Cached(string key, Func<Style> make)
    {
        if (!StyleCache.TryGetValue(key, out var s))
        {
            s = make();
            StyleCache[key] = s;
        }
        return s;
    }

    /// <summary>Troca as cores padrão (rosa e roxo do launcher) pelas cores do tema, dentro de um estilo em XAML.</summary>
    public static string Skin(string xaml)
    {
        string H(string hex) => hex.TrimStart('#');
        return xaml
            .Replace("F0609E", "@@A1@@").Replace("9B5CF0", "@@A2@@").Replace("B05CF0", "@@A2@@")
            .Replace("F472B6", "@@HI@@").Replace("F9A8D4", "@@SUB@@").Replace("E0509C", "@@A1@@")
            .Replace("@@A1@@", H(A1)).Replace("@@A2@@", H(A2)).Replace("@@HI@@", H(Hi)).Replace("@@SUB@@", H(Sub));
    }

    public static Style AccentButton(string radius = "12", string glow = "22") =>
        Cached("accent" + radius + "/" + glow, () => LiteWindow.ParseStyle(Skin(LiteWindow.AccentButtonXaml),
            ("@R", RStr(double.Parse(radius, CultureInfo.InvariantCulture))), ("@GLOW", glow)));

    public static Style GlassButton(string radius = "10") =>
        Cached("glass" + radius, () => LiteWindow.ParseStyle(Skin(LiteWindow.GlassButtonXaml),
            ("@R", RStr(double.Parse(radius, CultureInfo.InvariantCulture)))));

    public static Style BarStyle() => Cached("bar", () => LiteWindow.ParseStyle(Skin(LiteWindow.BarXaml)));
    public static Style CheckStyle() => Cached("check", () => LiteWindow.ParseStyle(Skin(LiteWindow.CheckXaml)));
    public static Style ComboStyle() => Cached("combo", () => LiteWindow.ParseStyle(Skin(LiteWindow.ComboXaml)));
    public static Style ComboItemStyle() => Cached("comboitem", () => LiteWindow.ParseStyle(Skin(LiteWindow.ComboItemXaml)));

    // Controle deslizante bonito (trilho com degradê e bolinha). Se o WPF reclamar do XAML, usa o padrão: nunca derruba a janela.
    private const string SliderXaml = @"
<Style TargetType='Slider'>
  <Setter Property='Focusable' Value='False'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Height' Value='26'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Slider'>
        <Grid Background='Transparent'>
          <Border Height='6' CornerRadius='3' Background='#33FFFFFF' VerticalAlignment='Center'/>
          <Track x:Name='PART_Track'>
            <Track.DecreaseRepeatButton>
              <RepeatButton Command='Slider.DecreaseLarge' Focusable='False' IsTabStop='False'>
                <RepeatButton.Template>
                  <ControlTemplate TargetType='RepeatButton'>
                    <Border Background='Transparent' Height='26'>
                      <Border Height='6' CornerRadius='3' VerticalAlignment='Center'>
                        <Border.Background>
                          <LinearGradientBrush StartPoint='0,0' EndPoint='1,0'>
                            <GradientStop Color='#F0609E' Offset='0'/>
                            <GradientStop Color='#9B5CF0' Offset='1'/>
                          </LinearGradientBrush>
                        </Border.Background>
                      </Border>
                    </Border>
                  </ControlTemplate>
                </RepeatButton.Template>
              </RepeatButton>
            </Track.DecreaseRepeatButton>
            <Track.Thumb>
              <Thumb Width='20' Height='20' Focusable='False'>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'>
                    <Ellipse Width='20' Height='20' Fill='White' Stroke='#F472B6' StrokeThickness='3'/>
                  </ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
            <Track.IncreaseRepeatButton>
              <RepeatButton Command='Slider.IncreaseLarge' Focusable='False' IsTabStop='False'>
                <RepeatButton.Template>
                  <ControlTemplate TargetType='RepeatButton'>
                    <Border Background='Transparent' Height='26'/>
                  </ControlTemplate>
                </RepeatButton.Template>
              </RepeatButton>
            </Track.IncreaseRepeatButton>
          </Track>
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

    public static Style SliderStyle() => Cached("slider", () =>
    {
        try
        {
            var xaml = Skin(SliderXaml).Replace("<Style ", "<Style " + LiteWindow.Ns + " ");
            return (Style)XamlReader.Parse(xaml);
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Beautiful: estilo do controle deslizante falhou (usa o padrão)", ex);
            return new Style(typeof(Slider));
        }
    });

    /// <summary>Carrega a imagem de fundo do jogador (ou null se não houver/não abrir).</summary>
    public static System.Windows.Media.Imaging.BitmapImage? LoadBackgroundImage()
    {
        var path = Look.BgImage;
        if (Look.BgStyle != "image" || string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        return LiteWindow.LoadImage(path, 1920);
    }
}
