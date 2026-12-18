using System.Net;
using System.Net.Sockets;
namespace TORB;
internal sealed class LoopbackDenyProxy : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource lifetime = new();
    private readonly List<Task> clients = [];
    private readonly Task accepting;
    internal int Port { get; }
    internal int RejectedRequests;
    internal LoopbackDenyProxy()
    {
        listener.Start(8); Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        accepting = AcceptAsync();
    }
    private async Task AcceptAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(lifetime.Token);
                lock (clients) { clients.RemoveAll(task => task.IsCompleted); clients.Add(RejectAsync(client)); }
            }
        }
        catch (Exception error) when (lifetime.IsCancellationRequested && error is OperationCanceledException or SocketException) { listener.Stop(); }
    }
    private async Task RejectAsync(TcpClient client)
    {
        using (client)
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                byte[] request = new byte[4096]; int received = await client.GetStream().ReadAsync(request, timeout.Token);
                if (received == 0) return;
                Interlocked.Increment(ref RejectedRequests);
                await client.GetStream().WriteAsync("HTTP/1.1 403 Forbidden\r\nConnection: close\r\nContent-Length: 0\r\n\r\n"u8.ToArray(), timeout.Token);
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or SocketException) { Interlocked.Increment(ref RejectedRequests); }
        }
    }
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel(); listener.Stop(); await accepting;
        Task[] pending; lock (clients) pending = clients.ToArray(); await Task.WhenAll(pending); lifetime.Dispose();
    }
}
