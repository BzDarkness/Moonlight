using System.Windows;

namespace MoonlightLauncher;

/// <summary>Aba Conversas do modo Beautiful: 💬 Moonlight (amigos e chat) + 🎮 Discord (ver BeautyDiscord.cs).</summary>
public sealed partial class BeautifulWindow
{
    private BeautyDiscordHost? _discordHost;

    private FrameworkElement BuildFriendsWithDiscord()
    {
        var chat = BuildHosted("Friends");
        _discordHost = new BeautyDiscordHost(_main, chat);
        return _discordHost;
    }

    // Janela escondida ou minimizada: o Discord (navegador) sai da memória; ao voltar, reabre sozinho.
    private void DiscordVisibilityChanged()
    {
        var onFriends = _currentIndex >= 0 && _currentIndex < _nav.Count && _nav[_currentIndex].Tag == "Friends";
        var active = IsVisible && WindowState != WindowState.Minimized && onFriends;
        if (active) _discordHost?.Shown();
        else _discordHost?.Hidden();
    }
}
