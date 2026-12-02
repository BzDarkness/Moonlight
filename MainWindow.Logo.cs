using System.Windows;

namespace MoonlightLauncher;

// Logo da tela de abertura (ver LogoStore.cs e LogoPicker.cs). Não depende do Golden Moon.
public partial class MainWindow
{
    /// <summary>"" = original, uma chave de ícone pronto ou "custom" (imagem do jogador).</summary>
    internal string SplashIconChoice => _state.SplashIcon ?? "";

    internal void SetSplashIcon(string key)
    {
        _state.SplashIcon = key ?? "";
        SaveState();
        RefreshSplashLogoPreview();
    }

    /// <summary>Usa uma imagem do jogador como logo. Devolve false se não deu para ler a imagem.</summary>
    internal bool SetSplashCustom(string path)
    {
        if (!LogoStore.ImportCustom(path)) return false;
        SetSplashIcon(LogoStore.CustomKey);
        return true;
    }

    internal void OpenLogoPicker(Window? owner) => LogoPicker.Show(owner ?? this, this);

    private void RefreshSplashLogoPreview()
    {
        try { SplashLogoPreview.Source = LogoStore.Load(_state.SplashIcon ?? "", 128); }
        catch (Exception ex) { LauncherLog.Write("Não consegui mostrar o logo da abertura nos Ajustes", ex); }
    }

    private void SplashLogo_Click(object sender, RoutedEventArgs e) => OpenLogoPicker(this);
}
