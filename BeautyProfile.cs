using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IOPath = System.IO.Path;

namespace MoonlightLauncher;

/// <summary>O que a pessoa escreveu no perfil. Foto e banner ficam como arquivos na pasta profile.</summary>
internal sealed class ProfileData
{
    public string DisplayName { get; set; } = "";
    public string Bio { get; set; } = "";
    public string Avatar { get; set; } = "";   // nome do arquivo da foto (dentro de profile/)
    public string Banner { get; set; } = "";   // nome do arquivo do banner (dentro de profile/)
}

/// <summary>
/// Perfil da pessoa no modo Beautiful: nome, frase, foto e banner. Fica em %AppData%\MoonlightLauncher\profile.
/// Fotos e banners podem ser PNG, JPG ou BMP; <b>GIF animado só com o Golden Moon</b>.
/// </summary>
internal static class BeautyProfile
{
    public const long MaxBytes = 15L * 1024 * 1024;
    public const int MaxBioLength = 140;
    public const int MaxNameLength = 24;

    private static readonly string Dir = IOPath.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher", "profile");

    private static string JsonPath => IOPath.Combine(Dir, "profile.json");

    private static ProfileData? _data;

    public static ProfileData Data
    {
        get
        {
            if (_data != null) return _data;
            try
            {
                if (File.Exists(JsonPath))
                    _data = JsonSerializer.Deserialize<ProfileData>(File.ReadAllText(JsonPath));
            }
            catch (Exception ex)
            {
                LauncherLog.Write("Perfil: arquivo ruim (começa vazio)", ex);
            }
            _data ??= new ProfileData();
            _data.DisplayName ??= "";
            _data.Bio ??= "";
            _data.Avatar ??= "";
            _data.Banner ??= "";
            return _data;
        }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(JsonPath, JsonSerializer.Serialize(Data, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { LauncherLog.Write("Perfil: não consegui salvar", ex); }
    }

    private static string? PathOf(string file)
    {
        if (string.IsNullOrEmpty(file)) return null;
        var p = IOPath.Combine(Dir, file);
        return File.Exists(p) ? p : null;
    }

    public static string? AvatarPath => PathOf(Data.Avatar);
    public static string? BannerPath => PathOf(Data.Banner);

    public static bool IsGif(string? path) =>
        path != null && string.Equals(IOPath.GetExtension(path), ".gif", StringComparison.OrdinalIgnoreCase);

    /// <summary>Guarda a foto ou o banner. kind = "avatar" ou "banner". Devolve false (e o motivo) se não puder.</summary>
    public static bool Import(string kind, string source, bool golden, out string error)
    {
        error = "";
        try
        {
            var ext = IOPath.GetExtension(source).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif"))
            {
                error = "Use uma imagem PNG, JPG ou BMP (GIF só com o Golden Moon).";
                return false;
            }

            if (ext == ".gif" && !golden)
            {
                error = "GIF animado é um benefício do Golden Moon 👑. Sem ele, use PNG, JPG ou BMP.";
                return false;
            }

            var info = new FileInfo(source);
            if (!info.Exists || info.Length > MaxBytes)
            {
                error = "Esse arquivo é grande demais (o máximo é 15 MB).";
                return false;
            }

            Directory.CreateDirectory(Dir);

            // tira a foto/banner antigo (qualquer extensão) antes de guardar o novo
            foreach (var old in Directory.EnumerateFiles(Dir, kind + ".*")) TryDelete(old);

            var name = kind + ext;
            File.Copy(source, IOPath.Combine(Dir, name), true);

            if (kind == "avatar") Data.Avatar = name; else Data.Banner = name;
            Save();
            return true;
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Perfil: não consegui guardar a imagem", ex);
            error = "Não consegui ler essa imagem. Tente outra.";
            return false;
        }
    }

    public static void Clear(string kind)
    {
        try
        {
            if (Directory.Exists(Dir))
                foreach (var old in Directory.EnumerateFiles(Dir, kind + ".*")) TryDelete(old);
        }
        catch { /* sem pasta: nada a apagar */ }

        if (kind == "avatar") Data.Avatar = ""; else Data.Banner = "";
        Save();
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch { /* em uso: o próximo envio troca */ }
    }

    /// <summary>
    /// Cria o elemento que mostra a imagem: um GIF que anda (só com Golden Moon) ou uma imagem parada.
    /// Devolve null se não há imagem ou ela não abre.
    /// </summary>
    public static FrameworkElement? CreateMedia(string? path, bool golden, Stretch stretch, int decodeWidth)
    {
        if (path == null || !File.Exists(path)) return null;

        try
        {
            if (IsGif(path) && golden)
            {
                var gif = new GifPlayer { Stretch = stretch };
                if (gif.Load(path, decodeWidth)) return gif;
            }

            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(path, UriKind.Absolute);
            bi.DecodePixelWidth = decodeWidth;
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bi.EndInit();
            bi.Freeze();

            var img = new Image { Source = bi, Stretch = stretch, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Perfil: não consegui abrir a imagem", ex);
            return null;
        }
    }
}

/// <summary>
/// Mostra um GIF animado (o WPF não anima GIF sozinho). Monta todos os quadros prontos uma vez (respeitando a
/// posição de cada quadro) e só gira o relógio enquanto estiver visível.
/// </summary>
internal sealed class GifPlayer : Image
{
    private readonly List<(BitmapSource Frame, int DelayMs)> _frames = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private int _index;

    public GifPlayer()
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        _timer.Tick += (_, _) => Step();
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) Start();
            else _timer.Stop();
        };
    }

    private static int Q(BitmapMetadata? m, string query)
    {
        try
        {
            var o = m?.GetQuery(query);
            return o == null ? 0 : Convert.ToInt32(o);
        }
        catch { return 0; }
    }

    public bool Load(string path, int decodeWidth)
    {
        try
        {
            var dec = new GifBitmapDecoder(new Uri(path, UriKind.Absolute),
                BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (dec.Frames.Count == 0) return false;

            BitmapMetadata? dm = null;
            try { dm = dec.Metadata as BitmapMetadata; }
            catch { /* esse GIF não informa o tamanho: usa o do primeiro quadro */ }
            int w = Q(dm, "/logscrdesc/Width");
            int h = Q(dm, "/logscrdesc/Height");
            if (w <= 0 || h <= 0)
            {
                w = dec.Frames[0].PixelWidth;
                h = dec.Frames[0].PixelHeight;
            }

            var scale = w > decodeWidth ? decodeWidth / (double)w : 1.0;
            var tw = Math.Max(1, (int)Math.Round(w * scale));
            var th = Math.Max(1, (int)Math.Round(h * scale));
            var canvas = new RenderTargetBitmap(tw, th, 96, 96, PixelFormats.Pbgra32);

            var count = Math.Min(dec.Frames.Count, 150);
            for (var i = 0; i < count; i++)
            {
                var f = dec.Frames[i];
                BitmapMetadata? md = null;
                try { md = f.Metadata as BitmapMetadata; }
                catch { /* sem informações do quadro: usa 100 ms e posição 0,0 */ }
                int left = Q(md, "/imgdesc/Left"), top = Q(md, "/imgdesc/Top");
                var delay = Q(md, "/grctlext/Delay") * 10;
                var disposal = Q(md, "/grctlext/Disposal");
                if (delay < 20) delay = 100;   // os navegadores também tratam 0–10 ms como 100 ms

                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                    dc.DrawImage(f, new Rect(left * scale, top * scale, f.PixelWidth * scale, f.PixelHeight * scale));
                canvas.Render(dv);

                var snap = new WriteableBitmap(canvas);
                snap.Freeze();
                _frames.Add((snap, delay));

                if (disposal == 2) canvas.Clear(); // este quadro pede fundo limpo antes do próximo
            }

            if (_frames.Count == 0) return false;
            Source = _frames[0].Frame;
            return true;
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Perfil: não consegui abrir o GIF", ex);
            _frames.Clear();
            return false;
        }
    }

    private void Start()
    {
        if (_frames.Count < 2 || !IsLoaded || !IsVisible) return;
        _timer.Interval = TimeSpan.FromMilliseconds(_frames[_index].DelayMs);
        if (!_timer.IsEnabled) _timer.Start();
    }

    private void Step()
    {
        if (_frames.Count < 2) return;
        _index = (_index + 1) % _frames.Count;
        Source = _frames[_index].Frame;
        _timer.Interval = TimeSpan.FromMilliseconds(_frames[_index].DelayMs);
    }
}
