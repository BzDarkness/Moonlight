using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MoonlightLauncher;

/// <summary>
/// Traduz as legendas (descrições) dos mods de inglês para português, para o modo Beautiful.
/// REGRA: o nome do mod NUNCA é traduzido. Antes de traduzir, o nome que aparece dentro da descrição é trocado por uma
/// marca neutra e, depois, devolvido exatamente como estava. O nome mostrado no cartão nem passa por aqui.
/// As traduções ficam guardadas em %AppData%\MoonlightLauncher\traducoes-pt.json (o que já foi traduzido não gasta internet).
/// </summary>
internal static class Translator
{
    private const string Token = "QZMODQZ";
    private const int MaxChars = 700;

    private static readonly HttpClient Http = CreateHttp();
    private static readonly SemaphoreSlim Gate = new(3);
    private static readonly ConcurrentDictionary<string, string> Cache = new();
    private static readonly object FileLock = new();
    private static bool _loaded;
    private static int _unsaved;

    private static readonly string CacheFile = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher", "traducoes-pt.json");

    private static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MoonlightLauncher/1.0");
        return c;
    }

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        lock (FileLock)
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(CacheFile)) return;
                var dict = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(CacheFile));
                if (dict == null) return;
                foreach (var kv in dict) Cache[kv.Key] = kv.Value;
            }
            catch { /* cache ruim: começa vazio */ }
        }
    }

    private static string Protect(string text, string title, out bool did)
    {
        did = false;
        if (title.Length < 3) return text;
        if (text.IndexOf(title, StringComparison.OrdinalIgnoreCase) < 0) return text;
        did = true;
        return Regex.Replace(text, Regex.Escape(title), Token, RegexOptions.IgnoreCase);
    }

    private static string Restore(string text, string title) =>
        Regex.Replace(text, Token, _ => title, RegexOptions.IgnoreCase);

    /// <summary>Já temos essa tradução guardada? (não usa a internet)</summary>
    public static bool TryCached(string text, string title, out string pt)
    {
        pt = text;
        if (string.IsNullOrWhiteSpace(text)) return true;
        EnsureLoaded();

        var key = Protect(Clip(text), title, out _);
        if (!Cache.TryGetValue(key, out var hit)) return false;
        pt = Restore(hit, title);
        return true;
    }

    private static string Clip(string text) => text.Length <= MaxChars ? text : text.Substring(0, MaxChars);

    /// <summary>Traduz a legenda para português. Devolve null se não deu (sem internet etc.): aí o inglês continua.</summary>
    public static async Task<string?> ToPortugueseAsync(string text, string title, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        if (TryCached(text, title, out var cached)) return cached;

        var protectedText = Protect(Clip(text), title, out var did);

        var result = await TranslateRawAsync(protectedText, ct);
        if (result == null) return null;

        // A marca do nome se perdeu na tradução? Traduz de novo sem proteger (melhor do que perder o nome).
        if (did && result.IndexOf(Token, StringComparison.OrdinalIgnoreCase) < 0)
        {
            var raw = Clip(text);
            var again = await TranslateRawAsync(raw, ct);
            if (again == null) return null;
            Remember(raw, again);
            return again;
        }

        Remember(protectedText, result);
        return Restore(result, title);
    }

    private static void Remember(string key, string value)
    {
        if (Cache.Count > 6000) Cache.Clear();
        Cache[key] = value;
        if (Interlocked.Increment(ref _unsaved) >= 12) Flush();
    }

    /// <summary>Grava as traduções no disco (chamado de tempos em tempos e ao fechar a aba Mods).</summary>
    public static void Flush()
    {
        Interlocked.Exchange(ref _unsaved, 0);
        _ = Task.Run(() =>
        {
            lock (FileLock)
            {
                try
                {
                    var dir = System.IO.Path.GetDirectoryName(CacheFile)!;
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(CacheFile, JsonSerializer.Serialize(Cache.ToDictionary(k => k.Key, v => v.Value)));
                }
                catch { /* não é crítico */ }
            }
        });
    }

    private static async Task<string?> TranslateRawAsync(string text, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var viaGoogle = await TryGoogleAsync(text, ct);
            if (!string.IsNullOrWhiteSpace(viaGoogle)) return viaGoogle;
            return await TryMyMemoryAsync(text, ct);
        }
        finally { Gate.Release(); }
    }

    private static async Task<string?> TryGoogleAsync(string text, CancellationToken ct)
    {
        try
        {
            var url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=pt&dt=t&q=" + Uri.EscapeDataString(text);
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0) return null;
            var parts = root[0];
            if (parts.ValueKind != JsonValueKind.Array) return null;

            var sb = new StringBuilder();
            foreach (var seg in parts.EnumerateArray())
                if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                    sb.Append(seg[0].GetString());
            return sb.Length == 0 ? null : sb.ToString();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    private static async Task<string?> TryMyMemoryAsync(string text, CancellationToken ct)
    {
        try
        {
            var url = "https://api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(text) +
                      "&langpair=" + Uri.EscapeDataString("en|pt-BR");
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("responseData", out var rd) &&
                rd.TryGetProperty("translatedText", out var t) && t.ValueKind == JsonValueKind.String)
            {
                var s = t.GetString();
                return string.IsNullOrWhiteSpace(s) ? null : System.Net.WebUtility.HtmlDecode(s);
            }
            return null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return null; }
    }
}
