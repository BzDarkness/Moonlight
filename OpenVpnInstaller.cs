using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace MoonlightLauncher;

// ===========================================================================================================
//  Instala o OpenVPN sozinho (só na primeira vez que a pessoa liga a VPN).
//  O instalador oficial (.msi) vem DENTRO do launcher (Assets\openvpn), então não precisa baixar nada.
//  O Windows só pede a permissão de administrador (um clique em "Sim").
// ===========================================================================================================
internal static class OpenVpnInstaller
{
    public const string ResourceName = "MoonlightLauncher.OpenVPN.msi";

    private static string VpnDir => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher", "vpn");

    // Marca que foi o launcher quem instalou o OpenVPN (para avisar na hora de desinstalar).
    private static string MarkerPath => System.IO.Path.Combine(VpnDir, "instalado-pelo-launcher.txt");
    public static bool InstalledByLauncher => File.Exists(MarkerPath);

    /// <summary>Devolve o caminho do openvpn.exe; se não estiver instalado, instala e devolve.</summary>
    public static async Task<string> EnsureInstalledAsync(CancellationToken ct = default)
    {
        var exe = VpnConnection.FindOpenVpn();
        if (exe != null) return exe;

        var dir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MoonlightLauncher", "vpn");
        Directory.CreateDirectory(dir);
        var msi = System.IO.Path.Combine(dir, "OpenVPN-instalador.msi");
        var log = System.IO.Path.Combine(dir, "openvpn-instalacao.log");

        // Tira o instalador de dentro do launcher.
        using (var res = typeof(OpenVpnInstaller).Assembly.GetManifestResourceStream(ResourceName))
        {
            if (res == null)
                throw new InvalidOperationException("O instalador do OpenVPN não veio junto com este launcher.");
            using var fs = File.Create(msi);
            await res.CopyToAsync(fs, ct);
        }

        try
        {
            // /passive = mostra só a barrinha de progresso, sem perguntas. /norestart = nunca reinicia o PC.
            var psi = new ProcessStartInfo("msiexec.exe", $"/i \"{msi}\" /passive /norestart /l*v \"{log}\"")
            {
                UseShellExecute = true,
                Verb = "runas",                    // o instalador precisa de administrador
                WorkingDirectory = dir
            };

            Process? p;
            try { p = Process.Start(psi); }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                throw new InvalidOperationException("A permissão de administrador foi negada. Ela é necessária para instalar o OpenVPN.");
            }
            if (p == null) throw new InvalidOperationException("Não consegui abrir o instalador do OpenVPN.");

            using (p)
            {
                await p.WaitForExitAsync(ct);
                var code = p.ExitCode;
                // 0 = ok · 3010 = ok (o Windows só "sugere" reiniciar; não precisa para a VPN)
                if (code != 0 && code != 3010)
                {
                    if (code == 1602 || code == 1223)
                        throw new InvalidOperationException("A instalação do OpenVPN foi cancelada.");
                    LauncherLog.Write($"VPN: msiexec saiu com código {code} (log: {log})", null);
                    throw new InvalidOperationException($"A instalação do OpenVPN falhou (código {code}). Detalhes em: {log}");
                }
            }
        }
        finally
        {
            try { File.Delete(msi); } catch { /* não faz mal ficar */ }
        }

        exe = VpnConnection.FindOpenVpn();
        if (exe == null)
            throw new InvalidOperationException("Instalei o OpenVPN, mas não achei o openvpn.exe depois. Tente de novo.");
        try { File.WriteAllText(MarkerPath, "O OpenVPN foi instalado pelo Moonlight Launcher."); } catch { /* */ }
        return exe;
    }

    /// <summary>Código do produto (GUID do instalador) do OpenVPN instalado, ou null se não achar.</summary>
    private static string? FindProductCode()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var uninstall = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall == null) continue;
                foreach (var name in uninstall.GetSubKeyNames())
                {
                    if (!name.StartsWith("{", StringComparison.Ordinal)) continue;   // só instalações do tipo .msi
                    using var k = uninstall.OpenSubKey(name);
                    var display = k?.GetValue("DisplayName") as string;
                    if (display != null
                        && display.StartsWith("OpenVPN", StringComparison.OrdinalIgnoreCase)
                        && !display.Contains("Connect", StringComparison.OrdinalIgnoreCase))   // "OpenVPN Connect" é outro programa
                        return name;
                }
            }
            catch { /* tenta o outro registro */ }
        }
        return null;
    }

    /// <summary>Remove o OpenVPN do PC e apaga os arquivos da VPN do launcher.</summary>
    public static async Task UninstallAsync(CancellationToken ct = default)
    {
        var log = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "openvpn-desinstalacao.log");
        string? msi = null;
        string target;

        var code = FindProductCode();
        if (code != null)
        {
            target = code;                       // /x {GUID}
        }
        else if (VpnConnection.FindOpenVpn() != null)
        {
            // Não achei o registro: usa o instalador que vem junto para desinstalar.
            Directory.CreateDirectory(VpnDir);
            msi = System.IO.Path.Combine(VpnDir, "OpenVPN-instalador.msi");
            using (var res = typeof(OpenVpnInstaller).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (res == null) throw new InvalidOperationException("Não achei como desinstalar o OpenVPN neste PC.");
                using var fs = File.Create(msi);
                await res.CopyToAsync(fs, ct);
            }
            target = $"\"{msi}\"";
        }
        else
        {
            target = "";                         // já não está instalado: só limpa os arquivos
        }

        if (target != "")
        {
            try
            {
                var psi = new ProcessStartInfo("msiexec.exe", $"/x {target} /passive /norestart /l*v \"{log}\"")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = System.IO.Path.GetTempPath()
                };

                Process? p;
                try { p = Process.Start(psi); }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
                {
                    throw new InvalidOperationException("A permissão de administrador foi negada. Ela é necessária para desinstalar o OpenVPN.");
                }
                if (p == null) throw new InvalidOperationException("Não consegui abrir o desinstalador do OpenVPN.");

                using (p)
                {
                    await p.WaitForExitAsync(ct);
                    var exit = p.ExitCode;
                    // 0 = ok · 3010 = ok · 1605 = já não estava instalado
                    if (exit != 0 && exit != 3010 && exit != 1605)
                    {
                        if (exit == 1602 || exit == 1223)
                            throw new InvalidOperationException("A desinstalação do OpenVPN foi cancelada.");
                        LauncherLog.Write($"VPN: desinstalação saiu com código {exit} (log: {log})", null);
                        throw new InvalidOperationException($"A desinstalação do OpenVPN falhou (código {exit}). Detalhes em: {log}");
                    }
                }
            }
            finally
            {
                if (msi != null) { try { File.Delete(msi); } catch { /* */ } }
            }
        }

        if (VpnConnection.FindOpenVpn() != null)
            throw new InvalidOperationException("O OpenVPN ainda aparece no PC. Tente de novo ou remova em Configurações > Aplicativos.");

        // Some de vez: arquivos do launcher (perfil temporário, marca, logs).
        try { Directory.Delete(VpnDir, true); } catch { /* alguma coisa em uso: não faz mal */ }
        try { File.Delete(log); } catch { /* */ }
    }
}
