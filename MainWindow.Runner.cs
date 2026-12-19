using System.IO;

namespace MoonlightLauncher;

public partial class MainWindow
{
    /// <summary>Skin da conta ativa (para o boneco que corre na barra do modo Beautiful). Sem skin salva: null (boneco lunar).</summary>
    internal (byte[]? Png, bool Slim) BeautyCurrentSkin()
    {
        try
        {
            var acc = _active;
            if (acc != null && File.Exists(SkinFilePath(acc)))
                return (File.ReadAllBytes(SkinFilePath(acc)), acc.SkinSlim);
        }
        catch { /* sem skin: usa o boneco lunar */ }
        return (null, false);
    }
}
