using System.Windows;
using System.Windows.Controls;

namespace MoonlightLauncher;

// Aparência: fundo (estrelado / suave / limpo) e barra lateral (com nomes / só ícones).
// Tudo vale na hora e fica salvo em settings.json (AppState.SkyStyle e AppState.SideIconsOnly).
public partial class MainWindow
{
    private const double SideWidthFull = 92;
    private const double SideWidthIcons = 64;

    private bool _appearSync;

    private double SideWidth => _state.SideIconsOnly ? SideWidthIcons : SideWidthFull;
    private bool SkyClean => _state.SkyStyle == "Clean";
    private bool SkySoft => _state.SkyStyle == "Soft";

    // Marca os botões certos (sem disparar o clique) e aplica o que estava salvo.
    private void SyncAppearanceUi()
    {
        if (SkyStylePanel == null || SideStylePanel == null) return;

        _appearSync = true;
        try
        {
            var sky = _state.SkyStyle is "Soft" or "Clean" ? _state.SkyStyle : "Stars";
            foreach (var rb in SkyStylePanel.Children.OfType<RadioButton>())
                rb.IsChecked = (rb.Tag?.ToString() ?? "") == sky;

            var side = _state.SideIconsOnly ? "Icons" : "Labels";
            foreach (var rb in SideStylePanel.Children.OfType<RadioButton>())
                rb.IsChecked = (rb.Tag?.ToString() ?? "") == side;
        }
        finally { _appearSync = false; }

        UpdateSkyStyleInfo();
        ApplySideStyle();
    }

    private void UpdateSkyStyleInfo()
    {
        if (SkyStyleInfo == null) return;
        SkyStyleInfo.Text = _state.SkyStyle switch
        {
            "Soft" => "Suave: luzes e estrelinhas paradas, sem nenhuma animação (bem leve).",
            "Clean" => "Limpo: só o degradê do tema, sem estrelas nem luzes (o mais leve de todos).",
            _ => "Estrelado: o céu animado do Moonlight, com estrelas piscando e estrelas cadentes."
        };
    }

    private void SkyStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (_appearSync || !_themeUiReady || sender is not RadioButton rb) return;

        _state.SkyStyle = rb.Tag?.ToString() ?? "Stars";
        SaveState();
        UpdateSkyStyleInfo();

        _bg?.Build(Perf.Light || SkySoft);
        OnThemeChanged(); // mostra/esconde o céu e liga/pausa as animações
    }

    private void SideStyle_Checked(object sender, RoutedEventArgs e)
    {
        if (_appearSync || !_themeUiReady || sender is not RadioButton rb) return;

        _state.SideIconsOnly = (rb.Tag?.ToString() ?? "") == "Icons";
        SaveState();
        ApplySideStyle();
    }

    // Mostra ou esconde os nomes dos itens da barra lateral e ajusta a largura dela.
    private void ApplySideStyle()
    {
        var vis = _state.SideIconsOnly ? Visibility.Collapsed : Visibility.Visible;

        foreach (var rb in NavPanel.Children.OfType<RadioButton>().Append(GoldenNav))
        {
            if (rb.Content is not Panel panel) continue;
            foreach (var tb in panel.Children.OfType<TextBlock>())
                if ((tb.Tag as string) == "lbl") tb.Visibility = vis;
        }

        if (!Ps1.On) SideCol.Width = new GridLength(SideWidth);
    }
}
