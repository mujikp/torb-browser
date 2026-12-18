using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;

namespace TORB;

public sealed class TorSession : IDisposable
{
    public const int SocksPort = 38990;
    private readonly int socksPort;
    internal string? OwnedDirectory => temporary;
    internal int? OwnedProcessId => process?.Id;
    public TorSession(int socksPort = SocksPort)
    {
        if (socksPort is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(socksPort));
        this.socksPort = socksPort;
    }
    private Process? process;
    private string? temporary;
    public async Task StartAsync(Action<string> status, CancellationToken ct)
    {
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(x => x.Port == socksPort))
            throw new InvalidOperationException("TORBの接続ポートが使用中です。");
        var runtime = Path.Combine(AppContext.BaseDirectory, "Runtime");
        if (OperatingSystem.IsMacOS())
            runtime = Path.Combine(runtime, System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier);
        var exe = Path.Combine(runtime, "tor", OperatingSystem.IsWindows() ? "tor.exe" : "tor");
        if (!File.Exists(exe))
            throw new FileNotFoundException("同梱のTorが見つかりません。");
        VerifyRuntime(runtime);
        temporary = Path.Combine(Path.GetTempPath(), "TORB-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporary);
        var config = Path.Combine(temporary, "torrc");
        File.WriteAllText(config, "# TORB session configuration\n");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = runtime };
        string[] args = ["-f", config, "--DataDirectory", temporary, "--SocksPort", $"127.0.0.1:{socksPort} IsolateSOCKSAuth", "--ClientOnly", "1", "--SafeSocks", "1", "--ClientRejectInternalAddresses", "1", "--AvoidDiskWrites", "1", "--Log", "notice stdout", "--__OwningControllerProcess", Environment.ProcessId.ToString()];
        foreach (var arg in args)
            info.ArgumentList.Add(arg);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        process = new Process { StartInfo = info, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not { } line)
                return;
            var index = line.IndexOf("Bootstrapped ", StringComparison.Ordinal);
            if (index >= 0)
            {
                var part = line[(index + 13)..].Split('%')[0];
                if (int.TryParse(part, out var progress))
                    status($"Tor接続の準備 {progress}%");
                if (line.Contains("Bootstrapped 100%"))
                    ready.TrySetResult();
            }
        };
        process.ErrorDataReceived += (_, _) => { }; // No network details written to disk.
        process.Exited += (_, _) => ready.TrySetException(new IOException("Torが終了しました。"));
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await ready.Task.WaitAsync(TimeSpan.FromMinutes(3), ct);
        }
        catch { Dispose(); throw; }
    }
    public static void VerifyRuntime(string runtime)
    {
        var files = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(runtime, "integrity.json"))) ?? throw new InvalidDataException("Tor検査情報がありません。");
        var root = Path.GetFullPath(runtime) + Path.DirectorySeparatorChar;
        if (!files.ContainsKey(OperatingSystem.IsWindows() ? "tor/tor.exe" : "tor/tor"))
            throw new InvalidDataException("Torの検査対象がありません。");
        foreach (var (name, hash) in files)
        {
            var file = Path.GetFullPath(Path.Combine(runtime, name));
            if (!file.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Torの検査パスが不正です。");
            using var input = File.OpenRead(file);
            if (!Convert.ToHexString(SHA256.HashData(input)).Equals(hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("同梱Torのファイルが変わっています。");
        }
    }
    public void Dispose()
    {
        if (process != null)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5000);
                }
            }
            catch (InvalidOperationException) { }
            process.Dispose();
            process = null;
        }
        if (temporary != null)
        {
            // Only the unique directory created by this instance is removed.
            try
            {
                Directory.Delete(temporary, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            temporary = null;
        }
    }
}
