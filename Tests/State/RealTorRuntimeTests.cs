using TORB;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Diagnostics;
internal static class RealTorRuntimeTests
{
    internal static async Task Run()
    {
        var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start(); int port = ((IPEndPoint)reservation.LocalEndpoint).Port; reservation.Stop();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var session = new TorSession(port);
        int progress = 0; int? processId = null; string? directory = null;
        try
        {
            await session.StartAsync(message => { if (message.Contains("100%")) Interlocked.Exchange(ref progress, 100); }, deadline.Token);
            processId = session.OwnedProcessId; directory = session.OwnedDirectory;
            if (progress != 100 || processId == null) throw new Exception("Tor did not reach 100%.");
            Console.WriteLine("PASS bundled Tor reaches 100% on its own isolated SOCKS port");
            using var client = new TorWebClient(port);
            var uri = new Uri("https://check.torproject.org/api/ip");
            using var response = await client.ClientFor(uri).GetAsync(uri, deadline.Token);
            response.EnsureSuccessStatusCode();
            using var result = JsonDocument.Parse(await response.Content.ReadAsStringAsync(deadline.Token));
            if (!result.RootElement.GetProperty("IsTor").GetBoolean()) throw new Exception("Request did not use Tor.");
            Console.WriteLine("PASS actual HTTPS request through the production transport is reported as Tor");
        }
        finally { session.Dispose(); }
        bool isAlive;
        try { using var process = Process.GetProcessById(processId!.Value); isAlive = !process.HasExited; }
        catch (ArgumentException) { isAlive = false; }
        if (isAlive || directory != null && Directory.Exists(directory) || IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endpoint => endpoint.Port == port))
            throw new Exception("Owned Tor resources remain after disposal.");
        Console.WriteLine("PASS only the test Tor process, its temporary files and its SOCKS listener are released");
        Console.WriteLine("RESULT 3 real Tor runtime checks passed; no public IP or page content logged");
    }
}
