using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace MoonlightLauncher;

// ===========================================================================================================
//  SESSÃO VPN
//  • Busca servidores públicos do VPN Gate (vpngate.net), só dos Estados Unidos e do Brasil;
//  • mede o ping de cada um daqui do PC e mostra só os MELHORES (menor ping + maior velocidade);
//  • abas: Melhores / São Paulo / Estados Unidos;
//  • conecta pelo OpenVPN (openvpn.exe) e acompanha o estado pela interface de gerenciamento dele.
// ===========================================================================================================

internal sealed class VpnServer
{
    public string Host = "";
    public string Ip = "";
    public string Country = "";      // "BR" ou "US"
    public string City = "";         // vem da consulta de localização (pode ficar vazio)
    public string Region = "";       // estado
    public int PingMs = -1;          // medido aqui no PC
    public double SpeedMbps;
    public int Sessions;
    public double Rating;            // menor = melhor
    public string Operator = "";
    public string Config = "";       // texto do .ovpn
    public bool Custom;              // perfil importado pelo usuário

    public bool IsSaoPaulo =>
        Country == "BR" && (City.Contains("São Paulo", StringComparison.OrdinalIgnoreCase) ||
                            City.Contains("Sao Paulo", StringComparison.OrdinalIgnoreCase) ||
                            Region.Contains("São Paulo", StringComparison.OrdinalIgnoreCase) ||
                            Region.Contains("Sao Paulo", StringComparison.OrdinalIgnoreCase));

    public string Place
    {
        get
        {
            var country = Country == "BR" ? "Brasil" : Country == "US" ? "Estados Unidos" : Country;
            var local = !string.IsNullOrWhiteSpace(City) ? City : Region;
            return string.IsNullOrWhiteSpace(local) ? country : $"{local} · {country}";
        }
    }
}

/// <summary>Procura, mede e ordena os servidores.</summary>
internal static class VpnGate
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MoonlightLauncher/1.0");
        return c;
    }

    public const int TopPerRegion = 5;

    public static async Task<List<VpnServer>> FetchBestAsync(Action<string>? status, CancellationToken ct)
    {
        status?.Invoke("Baixando a lista de servidores…");
        string? csv = null;
        Exception? last = null;
        foreach (var url in new[] { "https://www.vpngate.net/api/iphone/", "http://www.vpngate.net/api/iphone/" })
        {
            try
            {
                csv = await Http.GetStringAsync(url, ct);
                if (!string.IsNullOrWhiteSpace(csv)) break;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { last = ex; LauncherLog.Write("VPN: falha ao baixar a lista em " + url, ex); }
        }

        if (string.IsNullOrWhiteSpace(csv))
            throw new InvalidOperationException("Não consegui baixar a lista de servidores (" + (last?.Message ?? "sem resposta") + ").");

        var all = Parse(csv);
        if (all.Count == 0)
            throw new InvalidOperationException("A lista veio sem servidores do Brasil ou dos Estados Unidos agora.");

        // Só os melhores de cada país entram na medição (poupa tempo e internet).
        var candidates = new List<VpnServer>();
        foreach (var grp in all.GroupBy(s => s.Country))
            candidates.AddRange(grp.OrderByDescending(s => s.SpeedMbps).Take(30));

        status?.Invoke($"Medindo o ping de {candidates.Count} servidores…");
        await MeasureAsync(candidates, ct);

        status?.Invoke("Descobrindo onde cada servidor fica…");
        await LocateAsync(candidates, ct);

        var good = candidates.Where(s => s.PingMs >= 0 && s.SpeedMbps >= 3).ToList();
        foreach (var s in good) s.Rating = s.PingMs + 1500.0 / Math.Max(s.SpeedMbps, 1);
        return good.OrderBy(s => s.Rating).ToList();
    }

    private static List<VpnServer> Parse(string csv)
    {
        var list = new List<VpnServer>();
        foreach (var raw in csv.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '*' || line[0] == '#') continue;

            var f = line.Split(',', 15);
            if (f.Length < 15) continue;

            var cc = f[6].Trim().ToUpperInvariant();
            if (cc != "BR" && cc != "US") continue;

            try
            {
                var cfg = Encoding.UTF8.GetString(Convert.FromBase64String(f[14].Trim()));
                if (!cfg.Contains("remote", StringComparison.Ordinal)) continue;

                long.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bps);
                int.TryParse(f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sessions);

                list.Add(new VpnServer
                {
                    Host = f[0].Trim(),
                    Ip = f[1].Trim(),
                    Country = cc,
                    SpeedMbps = bps / 1_000_000.0,
                    Sessions = sessions,
                    Operator = f[12].Trim(),
                    Config = cfg
                });
            }
            catch { /* linha estranha: ignora */ }
        }
        return list;
    }

    private static async Task MeasureAsync(List<VpnServer> servers, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(12);
        await Task.WhenAll(servers.Select(async s =>
        {
            await gate.WaitAsync(ct);
            try { s.PingMs = await BestPingAsync(s.Ip, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { s.PingMs = -1; }
            finally { gate.Release(); }
        }));
    }

    private static async Task<int> BestPingAsync(string ip, CancellationToken ct)
    {
        var best = -1;
        using var ping = new Ping();
        for (var i = 0; i < 3; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var r = await ping.SendPingAsync(ip, 1500);
                if (r.Status == IPStatus.Success)
                {
                    var ms = (int)Math.Max(1, r.RoundtripTime);
                    if (best < 0 || ms < best) best = ms;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { /* tenta de novo */ }
        }
        return best;
    }

    // Descobre cidade/estado (serve para achar quem está em São Paulo). Falhou? Fica só o país.
    private static async Task LocateAsync(List<VpnServer> servers, CancellationToken ct)
    {
        try
        {
            var withPing = servers.Where(s => s.PingMs >= 0).Take(100).ToList();
            if (withPing.Count == 0) return;

            var body = JsonSerializer.Serialize(withPing.Select(s => s.Ip));
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync("http://ip-api.com/batch?fields=status,query,city,regionName&lang=pt-BR", content, ct);
            if (!resp.IsSuccessStatusCode) return;

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (!el.TryGetProperty("query", out var q)) continue;
                var ip = q.GetString();
                var s = withPing.FirstOrDefault(x => x.Ip == ip);
                if (s == null) continue;
                if (el.TryGetProperty("city", out var c)) s.City = c.GetString() ?? "";
                if (el.TryGetProperty("regionName", out var r)) s.Region = r.GetString() ?? "";
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { LauncherLog.Write("VPN: não consegui descobrir a cidade dos servidores", ex); }
    }
}

/// <summary>Liga e desliga o OpenVPN. O processo roda como administrador (o Windows pergunta uma vez) e é
/// controlado por uma porta local de gerenciamento, então o launcher consegue desligar sem ser administrador.</summary>
internal sealed class VpnConnection
{
    public event Action<string, string>? StateChanged;   // (estado, detalhe)

    private Process? _proc;
    private TcpClient? _mgmt;
    private StreamWriter? _writer;
    private string? _cfgPath;
    private TaskCompletionSource<bool>? _connected;
    private static bool _exitHooked;

    public bool Active { get; private set; }

    public static string? FindOpenVpn()
    {
        var roots = new[]
        {
            Environment.GetEnvironmentVariable("ProgramFiles"),
            Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
            Environment.GetEnvironmentVariable("ProgramW6432")
        };
        foreach (var r in roots.Where(x => !string.IsNullOrEmpty(x)).Distinct())
        {
            var p = System.IO.Path.Combine(r!, "OpenVPN", "bin", "openvpn.exe");
            if (File.Exists(p)) return p;
        }
        return null;
    }

    private static (int Major, int Minor) OpenVpnVersion(string exe)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, "--version")
            {
                RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return (2, 4);
            var text = p.StandardOutput.ReadToEnd();
            p.WaitForExit(4000);
            var m = Regex.Match(text, @"OpenVPN\s+(\d+)\.(\d+)");
            if (m.Success) return (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
        }
        catch { /* assume antigo */ }
        return (2, 4);
    }

    public async Task ConnectAsync(string ovpn, string exe, CancellationToken ct)
    {
        if (Active) await DisconnectAsync();

        var dir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher", "vpn");
        Directory.CreateDirectory(dir);
        _cfgPath = System.IO.Path.Combine(dir, "atual.ovpn");

        var (maj, min) = OpenVpnVersion(exe);
        var sb = new StringBuilder(ovpn.Replace("\r", ""));
        sb.Append("\nauth-nocache\nconnect-retry-max 2\nconnect-timeout 12\n");
        if (maj > 2 || (maj == 2 && min >= 5))
            sb.Append("data-ciphers AES-256-GCM:AES-128-GCM:CHACHA20-POLY1305:AES-128-CBC:AES-256-CBC\ndata-ciphers-fallback AES-128-CBC\n");
        await File.WriteAllTextAsync(_cfgPath, sb.ToString(), ct);

        var port = FreePort();
        var psi = new ProcessStartInfo(exe,
            $"--config \"{_cfgPath}\" --management 127.0.0.1 {port} --verb 3")
        {
            UseShellExecute = true,
            Verb = "runas",                       // pede permissão de administrador (necessário p/ criar a rede virtual)
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = dir
        };

        _connected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        try { _proc = Process.Start(psi); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Cleanup();
            throw new InvalidOperationException("A permissão de administrador foi negada. Ela é necessária para ligar a VPN.");
        }

        if (!_exitHooked)
        {
            _exitHooked = true;
            AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { Instance?.KillNow(); } catch { /* */ } };
        }
        Instance = this;

        // Espera a porta de gerenciamento abrir.
        var ok = false;
        for (var i = 0; i < 40 && !ct.IsCancellationRequested; i++)
        {
            try
            {
                _mgmt = new TcpClient();
                await _mgmt.ConnectAsync(IPAddress.Loopback, port, ct);
                ok = true;
                break;
            }
            catch { _mgmt?.Dispose(); _mgmt = null; await Task.Delay(400, ct); }
        }

        if (!ok || _mgmt == null)
        {
            await DisconnectAsync();
            throw new InvalidOperationException("O OpenVPN não respondeu. Veja se o OpenVPN está instalado direito.");
        }

        Active = true;
        var stream = _mgmt.GetStream();
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        _ = Task.Run(() => ReadLoop(stream));
        await _writer.WriteLineAsync("state on");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(50));
        try
        {
            using (timeout.Token.Register(() => _connected.TrySetCanceled()))
                await _connected.Task;
        }
        catch (OperationCanceledException)
        {
            await DisconnectAsync();
            throw new InvalidOperationException("Demorou demais para conectar. Tente outro servidor da lista.");
        }
        catch
        {
            await DisconnectAsync();   // o servidor recusou ou o OpenVPN caiu: limpa tudo e repassa o erro
            throw;
        }
    }

    private void ReadLoop(NetworkStream stream)
    {
        try
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.StartsWith(">STATE:", StringComparison.Ordinal))
                {
                    var parts = line.Substring(7).Split(',');
                    if (parts.Length >= 2)
                    {
                        var state = parts[1];
                        var detail = parts.Length > 2 ? parts[2] : "";
                        StateChanged?.Invoke(state, detail);
                        if (state == "CONNECTED") _connected?.TrySetResult(true);
                        else if (state == "EXITING") _connected?.TrySetException(new InvalidOperationException("O servidor recusou a conexão."));
                    }
                }
                else if (line.StartsWith(">FATAL:", StringComparison.Ordinal))
                {
                    _connected?.TrySetException(new InvalidOperationException(line.Substring(7).Trim()));
                }
            }
        }
        catch { /* conexão de gerenciamento caiu */ }
        finally
        {
            var was = Active;
            Active = false;
            _connected?.TrySetException(new InvalidOperationException("A VPN foi encerrada."));
            if (was) StateChanged?.Invoke("DISCONNECTED", "");
        }
    }

    public async Task DisconnectAsync()
    {
        try
        {
            if (_writer != null) await _writer.WriteLineAsync("signal SIGTERM");
        }
        catch { /* já caiu */ }

        // Dá um tempinho para o OpenVPN fechar sozinho.
        for (var i = 0; i < 20; i++)
        {
            if (!Active && (_proc == null || ProcExited())) break;
            await Task.Delay(200);
        }

        try { if (_proc != null && !ProcExited()) _proc.Kill(); } catch { /* sem permissão: o SIGTERM já foi enviado */ }
        Cleanup();
        if (Instance == this) Instance = null;
    }

    private bool ProcExited()
    {
        try { return _proc == null || _proc.HasExited; }
        catch { return false; }
    }

    // Usado ao fechar o launcher: manda desligar e não espera.
    private void KillNow()
    {
        try { _writer?.WriteLine("signal SIGTERM"); } catch { /* */ }
    }

    private void Cleanup()
    {
        Active = false;
        try { _writer?.Dispose(); } catch { /* */ }
        try { _mgmt?.Dispose(); } catch { /* */ }
        _writer = null;
        _mgmt = null;
        _proc = null;
        try { if (_cfgPath != null && File.Exists(_cfgPath)) File.Delete(_cfgPath); } catch { /* */ }
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    private static VpnConnection? Instance;
}

// ===========================================================================================================
//  Parte da janela
// ===========================================================================================================

public partial class MainWindow
{
    private readonly VpnConnection _vpn = new();
    private List<VpnServer> _vpnAll = new();
    private VpnServer? _vpnCurrent;
    private string _vpnRegion = "best";
    private bool _vpnBusy;
    private bool _vpnHooked;
    private CancellationTokenSource? _vpnCts;

    private static readonly Brush VpnGreen = new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly Brush VpnAmber = new SolidColorBrush(Color.FromRgb(0xFF, 0xC9, 0x4A));
    private static readonly Brush VpnRed = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));

    // Chamado quando a aba VPN abre.
    private void VpnOnEnter()
    {
        if (!_vpnHooked)
        {
            _vpnHooked = true;
            _vpn.StateChanged += (state, detail) => Dispatcher.BeginInvoke(new Action(() => VpnOnState(state, detail)));
        }

        if (_vpnAll.Count == 0 && !_vpnBusy) _ = VpnRefreshAsync();
        else VpnRender();
    }

    private void VpnRegion_Checked(object sender, RoutedEventArgs e)
    {
        if (VpnList == null) return;
        _vpnRegion = (sender as RadioButton)?.Tag?.ToString() ?? "best";
        VpnRender();
    }

    private void VpnRefresh_Click(object sender, RoutedEventArgs e)
    {
        if (!_vpnBusy) _ = VpnRefreshAsync();
    }

    private async Task VpnRefreshAsync()
    {
        _vpnBusy = true;
        VpnRefreshBtn.IsEnabled = false;
        _vpnCts?.Cancel();
        _vpnCts = new CancellationTokenSource();
        var ct = _vpnCts.Token;

        try
        {
            VpnList.Children.Clear();
            VpnHint.Text = "🔎  Procurando os melhores servidores…";

            _vpnAll = await Task.Run(() => VpnGate.FetchBestAsync(
                s => Dispatcher.BeginInvoke(new Action(() => VpnHint.Text = "🔎  " + s)), ct), ct);
        }
        catch (OperationCanceledException) { /* trocou de aba ou fechou */ }
        catch (Exception ex)
        {
            LauncherLog.Write("VPN: falha ao atualizar", ex);
            VpnHint.Text = "⚠  " + ex.Message;
        }
        finally
        {
            _vpnBusy = false;
            VpnRefreshBtn.IsEnabled = true;
        }

        VpnRender();
    }

    private IEnumerable<VpnServer> VpnForRegion()
    {
        switch (_vpnRegion)
        {
            case "sp":
                var sp = _vpnAll.Where(s => s.IsSaoPaulo).Take(VpnGate.TopPerRegion).ToList();
                return sp;
            case "us":
                return _vpnAll.Where(s => s.Country == "US").Take(VpnGate.TopPerRegion);
            default:
                return _vpnAll.Where(s => s.Country == "BR").Take(3)
                    .Concat(_vpnAll.Where(s => s.Country == "US").Take(3))
                    .OrderBy(s => s.Rating);
        }
    }

    private void VpnRender()
    {
        if (VpnList == null) return;
        // O botão "Desinstalar VPN" só aparece se o OpenVPN estiver mesmo instalado.
        VpnUninstallBtn.Visibility = !_vpnConnecting && VpnConnection.FindOpenVpn() != null
            ? Visibility.Visible : Visibility.Collapsed;
        VpnList.Children.Clear();
        if (_vpnBusy) return;

        if (_vpnAll.Count == 0)
        {
            if (!VpnHint.Text.StartsWith("⚠", StringComparison.Ordinal))
                VpnHint.Text = "Nenhum servidor bom apareceu agora. Toque em Atualizar.";
            return;
        }

        var shown = VpnForRegion().ToList();

        if (shown.Count == 0 && _vpnRegion == "sp")
        {
            VpnHint.Text = "Nenhum servidor de São Paulo está online e rápido agora. Veja a aba Melhores ou tente Atualizar daqui a pouco.";
            return;
        }

        VpnHint.Text = _vpnRegion switch
        {
            "sp" => $"São Paulo · {shown.Count} melhor(es) agora, do mais rápido para o mais lento.",
            "us" => $"Estados Unidos · os {shown.Count} melhores agora, do mais rápido para o mais lento.",
            _ => $"Os melhores de São Paulo/Brasil e dos Estados Unidos agora ({shown.Count})."
        };

        for (var i = 0; i < shown.Count; i++)
            VpnList.Children.Add(VpnMakeCard(shown[i], i == 0));
    }

    private FrameworkElement VpnMakeCard(VpnServer s, bool best)
    {
        var connectedHere = _vpn.Active && _vpnCurrent != null && _vpnCurrent.Ip == s.Ip;

        var card = new Border
        {
            Style = (Style)FindResource("Card"),
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(18, 14, 18, 14)
        };
        if (connectedHere) card.BorderBrush = VpnGreen;

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badge = new Border
        {
            Width = 46, Height = 46, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        badge.SetResourceReference(Border.BackgroundProperty, "SurfaceHiBrush");
        badge.Child = new TextBlock
        {
            Text = s.Country, FontWeight = FontWeights.Bold, FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        grid.Children.Add(badge);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(new TextBlock { Text = s.Place, FontSize = 15.5, FontWeight = FontWeights.Bold });
        if (best)
            title.Children.Add(new TextBlock
            {
                Text = "  ⭐ Melhor", FontSize = 12, FontWeight = FontWeights.SemiBold,
                Foreground = VpnAmber, VerticalAlignment = VerticalAlignment.Center
            });
        info.Children.Add(title);

        var sub = new TextBlock { FontSize = 12.5, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
        sub.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        var pingText = s.PingMs >= 0 ? $"{s.PingMs} ms" : "ping ?";
        sub.Text = $"⚡ {pingText}   ·   ⬇ {s.SpeedMbps:0} Mbps   ·   👥 {s.Sessions} conectados";
        info.Children.Add(sub);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var btn = new Button
        {
            Style = (Style)FindResource(connectedHere ? "GhostButton" : "PlayButton"),
            Content = connectedHere ? "✓ Conectado" : "Conectar",
            Padding = new Thickness(22, 9, 22, 9),
            FontSize = 13.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            IsEnabled = !connectedHere,
            Tag = s
        };
        btn.Click += VpnConnect_Click;
        Grid.SetColumn(btn, 2);
        grid.Children.Add(btn);

        card.Child = grid;
        return card;
    }

    private async void VpnConnect_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is VpnServer s) await VpnConnectToAsync(s);
    }

    private async Task VpnConnectToAsync(VpnServer s)
    {
        if (_vpnConnecting) return;

        _vpnConnecting = true;
        VpnDisconnectBtn.Visibility = Visibility.Collapsed;

        try
        {
            // Primeira vez: instala o OpenVPN sozinho (o instalador vem dentro do launcher).
            var exe = VpnConnection.FindOpenVpn();
            if (exe == null)
            {
                VpnSetStatus("Preparando a VPN…",
                    "Instalando o OpenVPN (só na primeira vez) · aceite o pedido de administrador do Windows", VpnAmber);
                exe = await OpenVpnInstaller.EnsureInstalledAsync();
            }

            VpnSetStatus("Conectando…", $"{s.Place} · o Windows vai pedir permissão de administrador", VpnAmber);
            _vpnCurrent = s;
            await _vpn.ConnectAsync(s.Config, exe, CancellationToken.None);

            VpnSetStatus("VPN conectada", $"{s.Place} · {(s.PingMs >= 0 ? s.PingMs + " ms" : "ping ?")}", VpnGreen);
            VpnDisconnectBtn.Visibility = Visibility.Visible;
            _ = VpnShowPublicIpAsync(s);
        }
        catch (Exception ex)
        {
            LauncherLog.Write("VPN: falha ao conectar", ex);
            _vpnCurrent = null;
            VpnSetStatus("Não conectou", ex.Message, VpnRed);
        }
        finally
        {
            _vpnConnecting = false;
            VpnRender();
        }
    }

    private bool _vpnConnecting;

    private async Task VpnShowPublicIpAsync(VpnServer s)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var ip = (await http.GetStringAsync("https://api.ipify.org")).Trim();
            if (_vpn.Active && _vpnCurrent == s)
                VpnStatusSub.Text = $"{s.Place} · seu IP agora: {ip}";
        }
        catch { /* só um detalhe a mais */ }
    }

    private async void VpnDisconnect_Click(object sender, RoutedEventArgs e)
    {
        VpnDisconnectBtn.IsEnabled = false;
        try { await _vpn.DisconnectAsync(); }
        catch (Exception ex) { LauncherLog.Write("VPN: falha ao desconectar", ex); }

        _vpnCurrent = null;
        VpnDisconnectBtn.IsEnabled = true;
        VpnDisconnectBtn.Visibility = Visibility.Collapsed;
        VpnSetStatus("VPN desligada", "Você está usando a sua internet normal.", null);
        VpnRender();
    }

    private void VpnOnState(string state, string detail)
    {
        if (_vpnConnecting && state != "CONNECTED" && state != "DISCONNECTED" && state != "EXITING")
        {
            var txt = state switch
            {
                "CONNECTING" => "Procurando o servidor…",
                "WAIT" => "Esperando o servidor responder…",
                "AUTH" => "Verificando a conexão…",
                "GET_CONFIG" => "Recebendo as configurações…",
                "ASSIGN_IP" => "Pegando um IP novo…",
                "ADD_ROUTES" => "Ajustando a rota da internet…",
                _ => "Conectando…"
            };
            VpnStatusSub.Text = txt;
            return;
        }

        if (state == "DISCONNECTED" && !_vpnConnecting && _vpnCurrent != null)
        {
            _vpnCurrent = null;
            VpnDisconnectBtn.Visibility = Visibility.Collapsed;
            VpnSetStatus("VPN desligada", "A conexão foi encerrada.", null);
            VpnRender();
        }
    }

    private async void VpnUninstall_Click(object sender, RoutedEventArgs e)
    {
        if (_vpnConnecting) return;

        var msg = "Isto remove o OpenVPN deste PC e apaga os arquivos da VPN do launcher: a VPN some por completo.\n\n" +
                  "Se você quiser usar a VPN de novo depois, o launcher instala tudo sozinho outra vez.";
        if (!OpenVpnInstaller.InstalledByLauncher)
            msg += "\n\n⚠ Este OpenVPN já estava no PC antes do launcher. Se você usa o OpenVPN em outros programas, ele também será removido.";
        msg += "\n\nDesinstalar agora?";

        if (MessageBox.Show(this, msg, "VPN · desinstalar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _vpnConnecting = true;                       // trava os botões de conectar enquanto desinstala
        VpnUninstallBtn.IsEnabled = false;
        try
        {
            await _vpn.DisconnectAsync();
            _vpnCurrent = null;
            VpnDisconnectBtn.Visibility = Visibility.Collapsed;

            VpnSetStatus("Desinstalando a VPN…", "Aceite o pedido de administrador do Windows", VpnAmber);
            await OpenVpnInstaller.UninstallAsync();

            VpnSetStatus("VPN desinstalada", "O OpenVPN saiu do PC. Se ligar a VPN de novo, o launcher instala tudo outra vez.", null);
        }
        catch (Exception ex)
        {
            LauncherLog.Write("VPN: falha ao desinstalar", ex);
            VpnSetStatus("Não desinstalou", ex.Message, VpnRed);
        }
        finally
        {
            _vpnConnecting = false;
            VpnUninstallBtn.IsEnabled = true;
            VpnRender();
        }
    }

    private void VpnSetStatus(string title, string sub, Brush? dot)
    {
        VpnStatusTitle.Text = title;
        VpnStatusSub.Text = sub;
        if (dot != null) VpnStatusDot.Fill = dot;
        else VpnStatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Muted");
    }

    private async void VpnImport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Escolha um perfil de VPN (.ovpn)",
            Filter = "Perfil OpenVPN (*.ovpn)|*.ovpn|Todos os arquivos|*.*"
        };
        if (dlg.ShowDialog(this) != true) return;

        try
        {
            var text = await File.ReadAllTextAsync(dlg.FileName);
            if (!text.Contains("remote", StringComparison.Ordinal))
            {
                MessageBox.Show(this, "Esse arquivo não parece um perfil OpenVPN (não achei a linha \"remote\").",
                    "VPN", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            await VpnConnectToAsync(new VpnServer
            {
                Host = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName),
                Ip = "custom-" + Guid.NewGuid().ToString("N"),
                Country = "VPN",
                City = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName),
                Config = text,
                Custom = true
            });
        }
        catch (Exception ex)
        {
            LauncherLog.Write("VPN: falha ao importar perfil", ex);
            MessageBox.Show(this, "Não consegui abrir o arquivo: " + ex.Message, "VPN", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
