using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IOPath = System.IO.Path;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace MoonlightLauncher;

/// <summary>
/// Aba "Conversas" do modo Beautiful com duas partes: 💬 Moonlight (os amigos e o chat do launcher, a tela de sempre)
/// e 🎮 Discord (o Discord de verdade, dentro do launcher).
///
/// Como funciona e por que é seguro:
///  • O Discord abre num navegador embutido (WebView2 do Windows) e a pessoa entra na conta NA PÁGINA OFICIAL do Discord.
///    O launcher nunca vê a senha, o código 2FA nem o token: ele só guarda a sessão (cookies) numa pasta própria,
///    em %AppData%\MoonlightLauncher\discord-web, igual a um navegador. Por isso a conta fica conectada na próxima vez.
///  • Não usa bot, nem token de usuário, nem "selfbot" (isso quebra os Termos do Discord e arrisca banir a conta).
///  • Quando a pessoa sai da aba (ou o launcher esconde/minimiza), o navegador é DESTRUÍDO e a memória volta ao Windows,
///    do mesmo jeito que as outras abas dormem. Ao voltar, a sessão continua conectada.
/// </summary>
internal sealed class BeautyDiscordHost : Border
{
    private const string Blurple = "#5865F2";
    private const string DiscordBg = "#202225";
    private const string LoginUrl = "https://discord.com/login";
    private const string AppUrl = "https://discord.com/app";

    private static readonly string Dir = IOPath.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher");
    private static readonly string DataDir = IOPath.Combine(Dir, "discord-web");
    private static readonly string FlagFile = IOPath.Combine(Dir, "discord-connected.flag");

    private static CoreWebView2Environment? _env;

    private readonly MainWindow _main;
    private readonly FrameworkElement _chatPage;
    private readonly Grid _discordArea = new() { Background = LiteWindow.Rgb(DiscordBg), Visibility = Visibility.Collapsed };
    private readonly Grid _overlay = new() { Background = LiteWindow.Rgb(DiscordBg) };
    private readonly StackPanel _overlayBody = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 460 };
    private readonly Button _segChat = new();
    private readonly Button _segDiscord = new();
    private readonly Button _btnReload = new();
    private readonly Button _btnBrowser = new();
    private readonly Button _btnLogout = new();
    private readonly TextBlock _stateText = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), FontSize = 12 };

    private WebView2? _web;
    private bool _discordOpen;   // a parte "Discord" está escolhida
    private bool _visible;       // a aba Conversas está na tela
    private int _gen;            // identifica a "vida" atual do navegador (para ignorar respostas atrasadas)

    private static bool Connected => File.Exists(FlagFile);

    public BeautyDiscordHost(MainWindow main, FrameworkElement chatPage)
    {
        _main = main;
        _chatPage = chatPage;
        Background = Brushes.Transparent;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // ---------- Barra de cima: 💬 Moonlight | 🎮 Discord  ......  status e ações ----------
        var bar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var seg = new StackPanel { Orientation = Orientation.Horizontal };
        Setup(_segChat, "💬  Moonlight", 130);
        Setup(_segDiscord, "🎮  Discord", 130);
        _segChat.Click += (_, _) => Pick(false);
        _segDiscord.Click += (_, _) => Pick(true);
        seg.Children.Add(_segChat);
        seg.Children.Add(_segDiscord);
        Grid.SetColumn(seg, 0);
        bar.Children.Add(seg);

        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(_stateText);
        Setup(_btnReload, "⟳  Recarregar", 120);
        Setup(_btnBrowser, "↗  Navegador", 120);
        Setup(_btnLogout, "Sair do Discord", 140);
        _btnReload.Click += (_, _) => { try { _web?.CoreWebView2?.Reload(); } catch { /* */ } };
        _btnBrowser.Click += (_, _) => _main.BeautyOpenUrl(AppUrl);
        _btnLogout.Click += async (_, _) => await LogoutAsync();
        right.Children.Add(_btnReload);
        right.Children.Add(_btnBrowser);
        right.Children.Add(_btnLogout);
        Grid.SetColumn(right, 2);
        bar.Children.Add(right);

        Grid.SetRow(bar, 0);
        root.Children.Add(bar);

        // ---------- Conteúdo ----------
        var content = new Grid();
        Grid.SetRow(content, 1);
        content.Children.Add(_chatPage);

        _overlay.Children.Add(_overlayBody);
        _discordArea.Children.Add(_overlay);   // o navegador entra por trás (índice 0) quando abre
        content.Children.Add(new Border
        {
            Child = _discordArea,
            CornerRadius = new CornerRadius(BeautyTheme.R(14)),
            ClipToBounds = true
        });
        root.Children.Add(content);

        Child = root;
        Refresh();
    }

    // ---------------------------------------------------------------------
    //  Ciclo de vida (chamado pela janela Beautiful)
    // ---------------------------------------------------------------------

    /// <summary>A aba Conversas apareceu (ou a janela voltou a ficar visível).</summary>
    public void Shown()
    {
        if (_visible && (!_discordOpen || _web != null)) return;
        _visible = true;
        if (!_discordOpen) return;

        // Conta já conectada: reabre sozinho. Sem conta, fica na tela de "Conectar" até a pessoa clicar.
        if (Connected) _ = OpenDiscordAsync(delay: true);
        else ShowWelcomeOrLoading();
    }

    /// <summary>A aba Conversas saiu da tela (ou a janela foi escondida/minimizada): o navegador some da memória.</summary>
    public void Hidden()
    {
        _visible = false;
        DisposeWeb();
        if (_discordOpen) ShowWelcomeOrLoading();
    }

    // ---------------------------------------------------------------------
    //  Troca entre Moonlight e Discord
    // ---------------------------------------------------------------------

    private void Pick(bool discord)
    {
        if (_discordOpen == discord) return;
        _discordOpen = discord;
        Refresh();

        if (!discord)
        {
            DisposeWeb();   // sai do Discord: libera a memória na hora
            return;
        }

        ShowWelcomeOrLoading();
        if (Connected) _ = OpenDiscordAsync(delay: false);   // já conectado: abre direto
    }

    private void Refresh()
    {
        _chatPage.Visibility = _discordOpen ? Visibility.Collapsed : Visibility.Visible;
        _discordArea.Visibility = _discordOpen ? Visibility.Visible : Visibility.Collapsed;

        _segChat.Style = _discordOpen ? BeautyTheme.GlassButton("11") : BeautyTheme.AccentButton("11", "16");
        _segDiscord.Style = _discordOpen ? BeautyTheme.AccentButton("11", "16") : BeautyTheme.GlassButton("11");

        var v = _discordOpen ? Visibility.Visible : Visibility.Collapsed;
        _btnReload.Visibility = v;
        _btnBrowser.Visibility = v;
        _btnLogout.Visibility = _discordOpen && Connected ? Visibility.Visible : Visibility.Collapsed;

        _stateText.Visibility = v;
        _stateText.Text = Connected ? "● Conta conectada" : "○ Não conectado";
        _stateText.Foreground = LiteWindow.Rgb(Connected ? "#57F287" : "#9AA0C8");
    }

    private static void Setup(Button b, string text, double width)
    {
        b.Content = text;
        b.Width = width;
        b.Height = 36;
        b.Margin = new Thickness(0, 0, 8, 0);
        b.Style = BeautyTheme.GlassButton("11");
    }

    // ---------------------------------------------------------------------
    //  Tela de boas-vindas / carregando / erro (aparece no lugar do navegador)
    // ---------------------------------------------------------------------

    private static TextBlock Tb(string text, double size, string hex, FontWeight? w = null, Thickness? margin = null) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = LiteWindow.Rgb(hex),
        FontWeight = w ?? FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = TextAlignment.Center,
        Margin = margin ?? new Thickness(0)
    };

    private Button DiscordButton(string text, Action act, bool primary)
    {
        var b = new Button
        {
            Content = text,
            Height = 42,
            MinWidth = 220,
            Margin = new Thickness(0, 14, 0, 0),
            Padding = new Thickness(18, 0, 18, 0),
            Style = primary ? BeautyTheme.AccentButton("12", "22") : BeautyTheme.GlassButton("12")
        };
        if (primary) b.Background = LiteWindow.Rgb(Blurple);
        b.Click += (_, _) => act();
        return b;
    }

    private void ShowOverlay(params UIElement[] items)
    {
        _overlayBody.Children.Clear();
        foreach (var i in items) _overlayBody.Children.Add(i);
        _overlay.Visibility = Visibility.Visible;
    }

    private void ShowWelcomeOrLoading()
    {
        if (Connected)
        {
            ShowOverlay(Tb("🎮", 42, "#FFFFFF"), Tb("Abrindo o Discord…", 16, "#FFFFFF", FontWeights.SemiBold, new Thickness(0, 8, 0, 0)));
            return;
        }

        ShowOverlay(
            Tb("🎮", 46, "#FFFFFF"),
            Tb("Conecte sua conta do Discord", 20, "#FFFFFF", FontWeights.Bold, new Thickness(0, 8, 0, 6)),
            Tb("Entre com a sua conta e use o Discord aqui dentro, sem sair do launcher: servidores, mensagens diretas e chamadas de voz.",
                13, "#B9BBBE", null, new Thickness(0, 0, 0, 10)),
            Tb("O login acontece na página oficial do Discord. O launcher não vê a sua senha nem o seu token; " +
               "ele só guarda a sessão neste computador, e você sai quando quiser em “Sair do Discord”.",
                12, "#8E9297"),
            DiscordButton("Conectar com o Discord", () => _ = OpenDiscordAsync(delay: false), true));
    }

    private void ShowError(string title, string detail, bool webView2Missing)
    {
        var items = new List<UIElement>
        {
            Tb("⚠", 40, "#FEE75C"),
            Tb(title, 17, "#FFFFFF", FontWeights.Bold, new Thickness(0, 8, 0, 6)),
            Tb(detail, 12.5, "#B9BBBE")
        };
        if (webView2Missing)
            items.Add(DiscordButton("Baixar o WebView2 da Microsoft", () => _main.BeautyOpenUrl("https://developer.microsoft.com/microsoft-edge/webview2/"), true));
        items.Add(DiscordButton("Tentar de novo", () => _ = OpenDiscordAsync(delay: false), !webView2Missing));
        ShowOverlay(items.ToArray());
    }

    // ---------------------------------------------------------------------
    //  Navegador embutido
    // ---------------------------------------------------------------------

    private async Task OpenDiscordAsync(bool delay)
    {
        if (!_discordOpen || _web != null) return;
        var gen = ++_gen;

        ShowOverlay(Tb("🎮", 42, "#FFFFFF"), Tb("Abrindo o Discord…", 16, "#FFFFFF", FontWeights.SemiBold, new Thickness(0, 8, 0, 0)));

        try
        {
            // O navegador é uma janela nativa e não acompanha a animação de troca de abas: espera a animação acabar.
            if (delay) await Task.Delay(700);
            if (gen != _gen || !_visible || !_discordOpen) return;

            Directory.CreateDirectory(DataDir);
            _env ??= await CoreWebView2Environment.CreateAsync(null, DataDir);
            if (gen != _gen || !_visible || !_discordOpen) return;

            var web = new WebView2
            {
                DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 32, 34, 37)
            };
            _web = web;
            _discordArea.Children.Insert(0, web);

            await web.EnsureCoreWebView2Async(_env);
            if (gen != _gen || !ReferenceEquals(_web, web)) return;   // fechou enquanto carregava

            var core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = true;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            try { core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark; } catch { /* WebView2 antigo */ }

            core.PermissionRequested += OnPermission;
            core.NewWindowRequested += OnNewWindow;
            core.SourceChanged += (_, _) => OnSource(core);
            core.NavigationCompleted += (_, e) =>
            {
                if (gen != _gen) return;
                if (e.IsSuccess) _overlay.Visibility = Visibility.Collapsed;
                else if (e.WebErrorStatus is CoreWebView2WebErrorStatus.HostNameNotResolved
                         or CoreWebView2WebErrorStatus.CannotConnect
                         or CoreWebView2WebErrorStatus.Disconnected
                         or CoreWebView2WebErrorStatus.ConnectionAborted
                         or CoreWebView2WebErrorStatus.Timeout)
                {
                    DisposeWeb();
                    ShowError("Sem conexão com o Discord", "Confira a sua internet e tente de novo.", false);
                }
            };

            _overlay.Visibility = Visibility.Collapsed;
            core.Navigate(Connected ? AppUrl : LoginUrl);
        }
        catch (Exception ex) when (gen == _gen)
        {
            LauncherLog.Write("Beautiful: o Discord não abriu", ex);
            DisposeWeb();
            var missing = ex is WebView2RuntimeNotFoundException || ex.GetType().Name.Contains("RuntimeNotFound");
            ShowError(
                missing ? "O Discord precisa do WebView2" : "Não consegui abrir o Discord",
                missing
                    ? "O Windows 11 já traz o WebView2. No Windows 10, instale o “WebView2 Runtime” (gratuito) e abra esta aba de novo."
                    : ex.Message,
                missing);
        }
        catch
        {
            // a aba foi fechada no meio do caminho: nada a fazer
        }
    }

    // Marca a conta como conectada assim que o Discord chega na tela de servidores/mensagens.
    private void OnSource(CoreWebView2 core)
    {
        try
        {
            var src = core.Source ?? "";
            if (!src.StartsWith("https://discord.com/channels", StringComparison.OrdinalIgnoreCase)) return;
            if (!Connected)
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FlagFile, DateTime.UtcNow.ToString("o"));
                Refresh();
            }
        }
        catch { /* */ }
    }

    private static bool IsDiscordHost(string? uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return false;
        return u.Host.Equals("discord.com", StringComparison.OrdinalIgnoreCase)
            || u.Host.EndsWith(".discord.com", StringComparison.OrdinalIgnoreCase);
    }

    // Microfone, câmera e avisos só para o próprio Discord (chamadas de voz); o resto é negado.
    private static void OnPermission(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        var allowed = IsDiscordHost(e.Uri) && e.PermissionKind is
            CoreWebView2PermissionKind.Microphone or CoreWebView2PermissionKind.Camera
            or CoreWebView2PermissionKind.Notifications or CoreWebView2PermissionKind.ClipboardRead;
        e.State = allowed ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
    }

    // Links que o Discord abre em janela nova vão para o navegador do Windows (o launcher não vira um navegador).
    private void OnNewWindow(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        try { _main.BeautyOpenUrl(e.Uri); } catch { /* */ }
    }

    private void DisposeWeb()
    {
        _gen++;
        var w = _web;
        _web = null;
        if (w == null) return;

        try { _discordArea.Children.Remove(w); } catch { /* */ }
        try { w.Dispose(); } catch { /* */ }
        _main.BeautyFreeMemory();   // devolve a memória do navegador ao Windows
    }

    // ---------------------------------------------------------------------
    //  Sair da conta
    // ---------------------------------------------------------------------

    private async Task LogoutAsync()
    {
        try
        {
            var core = _web?.CoreWebView2;
            if (core != null)
            {
                core.CookieManager.DeleteAllCookies();
                await core.Profile.ClearBrowsingDataAsync();
            }
        }
        catch (Exception ex) { LauncherLog.Write("Beautiful: erro ao limpar a sessão do Discord", ex); }

        DisposeWeb();
        try { if (File.Exists(FlagFile)) File.Delete(FlagFile); } catch { /* */ }
        Refresh();
        ShowWelcomeOrLoading();
    }
}
