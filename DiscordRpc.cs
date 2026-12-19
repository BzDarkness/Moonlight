using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using IOPath = System.IO.Path;

namespace MoonlightLauncher;

/// <summary>
/// Discord Rich Presence (o "Jogando ..." no perfil do Discord).
///
/// Como funciona: o Discord instalado no PC abre um "cano" local (discord-ipc-0 ... 9). O launcher conecta nele,
/// diz qual é o aplicativo (Application ID) e manda a atividade. Tudo fica dentro do seu computador:
/// não pede login, não usa token e não manda nada para servidor nenhum além do próprio Discord.
///
///  • Launcher aberto:            "Usando MoonlightLauncher"
///  • Minecraft aberto pelo launcher: "Usando MoonlightLauncher" + "Jogando Minecraft Java Edition" (com o tempo de jogo)
///
/// O Application ID vem do arquivo %AppData%\MoonlightLauncher\discord-appid.txt (se existir) ou da constante abaixo.
/// Sem Application ID, ou com o Discord fechado, ele não faz nada e não atrapalha o launcher.
/// </summary>
internal static class DiscordRpc
{
    /// <summary>Cole aqui o "Application ID" do seu aplicativo em discord.com/developers/applications (ou use o discord-appid.txt).</summary>
    private const string BuiltInAppId = "1583687334581379185";

    /// <summary>Nome da imagem enviada em Rich Presence → Art Assets, no portal de desenvolvedores do Discord.</summary>
    private const string LargeImageKey = "minecraft";

    private sealed record Activity(string Details, string? State, long StartUnix, string? LargeText);

    private static readonly string AppIdFile = IOPath.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher", "discord-appid.txt");

    private static readonly object Gate = new();
    private static readonly SemaphoreSlim Wake = new(0, int.MaxValue);
    private static readonly long LauncherStart = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private static CancellationTokenSource? _cts;
    private static Activity? _want;
    private static bool _enabled = true;

    // ---------- API usada pelo launcher ----------

    /// <summary>Liga/desliga a presença (a opção em Ajustes). Desligando, a atividade some do perfil na hora.</summary>
    public static void Configure(bool enabled)
    {
        lock (Gate) _enabled = enabled;
        if (enabled) EnsureStarted();
        Poke();
    }

    /// <summary>Launcher aberto, sem jogo rodando.</summary>
    public static void ShowLauncher()
    {
        lock (Gate) _want = new Activity("Usando MoonlightLauncher", null, LauncherStart, "Moonlight Launcher");
        EnsureStarted();
        Poke();
    }

    /// <summary>Minecraft aberto pelo launcher.</summary>
    public static void ShowPlaying()
    {
        lock (Gate) _want = new Activity("Usando MoonlightLauncher", "Jogando Minecraft Java Edition",
            DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "Minecraft Java Edition");
        EnsureStarted();
        Poke();
    }

    /// <summary>Ao fechar o launcher. O Discord também limpa a atividade sozinho quando a conexão cai.</summary>
    public static void Stop()
    {
        try { _cts?.Cancel(); } catch { /* */ }
    }

    // ---------- Conexão ----------

    private static string AppId
    {
        get
        {
            try
            {
                if (File.Exists(AppIdFile))
                {
                    var id = File.ReadAllText(AppIdFile).Trim();
                    if (id.Length > 0) return id;
                }
            }
            catch { /* usa o embutido */ }
            return BuiltInAppId;
        }
    }

    private static void EnsureStarted()
    {
        lock (Gate)
        {
            if (_cts != null && !_cts.IsCancellationRequested) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _ = Task.Run(() => RunAsync(token));
        }
    }

    private static void Poke()
    {
        try { Wake.Release(); } catch { /* */ }
    }

    private static async Task RunAsync(CancellationToken ct)
    {
        var warnedNoId = false;
        while (!ct.IsCancellationRequested)
        {
            NamedPipeClientStream? pipe = null;
            try
            {
                var appId = AppId;
                if (appId.Length == 0)
                {
                    if (!warnedNoId)
                    {
                        LauncherLog.Write("Discord RPC: sem Application ID (crie o arquivo discord-appid.txt em %AppData%\\MoonlightLauncher).");
                        warnedNoId = true;
                    }
                    await DelayAsync(30000, ct);
                    continue;
                }

                pipe = await ConnectAsync(ct);
                if (pipe == null)
                {
                    await DelayAsync(15000, ct); // Discord fechado: tenta de novo daqui a pouco
                    continue;
                }

                await WriteFrameAsync(pipe, 0, JsonSerializer.Serialize(new { v = 1, client_id = appId }), ct);
                var (op, ready) = await ReadFrameAsync(pipe, ct);
                if (op != 1 || !ready.Contains("READY", StringComparison.Ordinal))
                {
                    LauncherLog.Write("Discord RPC: o Discord recusou a conexão: " + ready);
                    await DelayAsync(60000, ct); // ID errado, por exemplo
                    continue;
                }

                LauncherLog.Write("Discord RPC: conectado.");
                while (!ct.IsCancellationRequested && pipe.IsConnected)
                {
                    Activity? want;
                    lock (Gate) want = _enabled ? _want : null;

                    await WriteFrameAsync(pipe, 1, BuildActivityJson(want), ct);
                    var (_, reply) = await ReadFrameAsync(pipe, ct);
                    if (reply.Contains("\"evt\":\"ERROR\"", StringComparison.Ordinal))
                        LauncherLog.Write("Discord RPC: erro ao enviar a atividade: " + reply);

                    // Espera uma mudança (jogo abriu/fechou) ou 20 s; reenviar de vez em quando também detecta Discord fechado.
                    await Wake.WaitAsync(TimeSpan.FromSeconds(20), ct);
                    await Task.Delay(300, ct); // junta mudanças seguidas (o Discord limita a frequência)
                    while (Wake.CurrentCount > 0) Wake.Wait(0);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                LauncherLog.Write("Discord RPC: conexão caiu (tenta de novo)", ex);
            }
            finally
            {
                try { pipe?.Dispose(); } catch { /* */ }
            }

            await DelayAsync(10000, ct);
        }
    }

    private static async Task DelayAsync(int ms, CancellationToken ct)
    {
        try { await Task.Delay(ms, ct); }
        catch (OperationCanceledException) { /* saindo */ }
    }

    private static async Task<NamedPipeClientStream?> ConnectAsync(CancellationToken ct)
    {
        for (var i = 0; i < 10; i++)
        {
            var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(1500);
                await pipe.ConnectAsync(timeout.Token);
                return pipe;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { pipe.Dispose(); throw; }
            catch { pipe.Dispose(); /* tenta o próximo número */ }
        }
        return null;
    }

    // ---------- Protocolo (4 bytes de opcode + 4 bytes de tamanho + JSON) ----------

    private static string BuildActivityJson(Activity? a)
    {
        object? activity = null;
        if (a != null)
        {
            var assets = new Dictionary<string, string> { ["large_image"] = LargeImageKey };
            if (!string.IsNullOrEmpty(a.LargeText)) assets["large_text"] = a.LargeText!;

            var dict = new Dictionary<string, object>
            {
                ["details"] = a.Details,
                ["timestamps"] = new Dictionary<string, long> { ["start"] = a.StartUnix },
                ["assets"] = assets,
            };
            if (!string.IsNullOrEmpty(a.State)) dict["state"] = a.State!;
            activity = dict;
        }

        return JsonSerializer.Serialize(new
        {
            cmd = "SET_ACTIVITY",
            args = new { pid = Environment.ProcessId, activity },
            nonce = Guid.NewGuid().ToString(),
        });
    }

    private static async Task WriteFrameAsync(Stream s, int op, string json, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var buf = new byte[8 + body.Length];
        BitConverter.GetBytes(op).CopyTo(buf, 0);
        BitConverter.GetBytes(body.Length).CopyTo(buf, 4);
        body.CopyTo(buf, 8);
        await s.WriteAsync(buf, ct);
        await s.FlushAsync(ct);
    }

    private static async Task<(int Op, string Json)> ReadFrameAsync(Stream s, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(8000);
        var head = new byte[8];
        await ReadExactAsync(s, head, timeout.Token);
        var op = BitConverter.ToInt32(head, 0);
        var len = BitConverter.ToInt32(head, 4);
        if (len < 0 || len > 1024 * 1024) throw new IOException("Resposta estranha do Discord.");
        var body = new byte[len];
        await ReadExactAsync(s, body, timeout.Token);
        return (op, Encoding.UTF8.GetString(body));
    }

    private static async Task ReadExactAsync(Stream s, byte[] buf, CancellationToken ct)
    {
        var read = 0;
        while (read < buf.Length)
        {
            var n = await s.ReadAsync(buf.AsMemory(read), ct);
            if (n == 0) throw new EndOfStreamException("O Discord fechou a conexão.");
            read += n;
        }
    }
}
