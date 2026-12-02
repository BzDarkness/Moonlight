using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IOPath = System.IO.Path;

namespace MoonlightLauncher;

/// <summary>Um logo que dá para escolher para a tela de abertura.</summary>
internal sealed record LogoPreset(string Key, string Label, string Asset);

/// <summary>
/// Logo da tela de abertura: o original do launcher, um dos ícones prontos ou uma imagem do próprio jogador
/// (guardada em %AppData%\MoonlightLauncher\logo-custom.png). A escolha fica em settings.json ("SplashIcon").
/// A abertura nasce ANTES de a janela principal carregar o estado, então aqui o settings.json é lido direto.
/// </summary>
internal static class LogoStore
{
    public const string CustomKey = "custom";

    public static readonly LogoPreset[] Presets =
    {
        new("", "Original", "logo.png"),
        new("redstone", "Redstone", "icons/icon_redstone.png"),
        new("anjo", "Anjo", "icons/icon_anjo.png"),
        new("mel", "Mel", "icons/icon_mel.png"),
        new("orbita", "Órbita", "icons/icon_orbita.png"),
        new("obsidiana", "Obsidiana", "icons/icon_obsidiana.png"),
        new("rei", "Rei", "icons/icon_rei.png"),
    };

    private static string Dir => IOPath.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher");

    public static string CustomPath => IOPath.Combine(Dir, "logo-custom.png");
    private static string SettingsPath => IOPath.Combine(Dir, "settings.json");

    public static bool HasCustom => File.Exists(CustomPath);

    /// <summary>Lê a escolha salva ("" = original, uma chave de ícone ou "custom").</summary>
    public static string ReadChoice()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return "";
            using var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath));
            if (doc.RootElement.TryGetProperty("SplashIcon", out var p) && p.ValueKind == JsonValueKind.String)
                return p.GetString() ?? "";
        }
        catch { /* arquivo ruim: usa o original */ }
        return "";
    }

    /// <summary>Carrega a imagem da escolha (já congelada, pode ir para qualquer thread). Nunca devolve null.</summary>
    public static ImageSource Load(string? choice, int decodeWidth = 256)
    {
        try
        {
            if (choice == CustomKey && HasCustom) return FromFile(CustomPath, decodeWidth);

            var preset = Presets.FirstOrDefault(p => p.Key == (choice ?? "")) ?? Presets[0];
            return FromPack(preset.Asset, decodeWidth);
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Não consegui carregar o logo escolhido (volta para o original)", ex);
            return FromPack("logo.png", decodeWidth);
        }
    }

    private static BitmapImage FromPack(string rel, int decodeWidth)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.UriSource = new Uri("pack://application:,,,/Assets/" + rel, UriKind.Absolute);
        bi.DecodePixelWidth = decodeWidth;
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    private static BitmapImage FromFile(string path, int decodeWidth)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.UriSource = new Uri(path, UriKind.Absolute);
        bi.DecodePixelWidth = decodeWidth;
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    /// <summary>Copia uma imagem do jogador (png, jpg, bmp, ico, gif) para a pasta do launcher, em PNG. Devolve false se não der.</summary>
    public static bool ImportCustom(string sourcePath)
    {
        try
        {
            var bi = FromFile(sourcePath, 512);
            Directory.CreateDirectory(Dir);

            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bi));
            var tmp = CustomPath + ".tmp";
            using (var fs = File.Create(tmp)) enc.Save(fs);
            File.Move(tmp, CustomPath, true);
            return true;
        }
        catch (Exception ex)
        {
            LauncherLog.Write("Não consegui importar o logo escolhido", ex);
            return false;
        }
    }
}
