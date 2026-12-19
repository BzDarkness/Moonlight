using System.Windows;

namespace MoonlightLauncher;

public partial class MainWindow
{
    // ---------- Ajustes → Discord (Rich Presence) ----------

    private void InitDiscordRpcSettings()
    {
        DiscordRpcToggle.IsChecked = _state.DiscordRpc;
    }

    private void DiscordRpcToggle_Click(object sender, RoutedEventArgs e)
    {
        _state.DiscordRpc = DiscordRpcToggle.IsChecked == true;
        SaveState();
        DiscordRpc.Configure(_state.DiscordRpc);
    }
}
