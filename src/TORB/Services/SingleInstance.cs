using System.IO.Pipes;
using System.Security.Principal;
namespace TORB.Desktop;
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex mutex;
    private readonly CancellationTokenSource lifetime = new();
    private static string PipeName => "ConvenienceApps.TORB." + WindowsIdentity.GetCurrent().User!.Value;
    internal bool IsFirst { get; }
    internal string? ActivationFailure { get; private set; }
    internal SingleInstance()
    {
        // Mutex ownership stays on the STA until Application.Start returns.
        mutex = new Mutex(true, @"Local\ConvenienceApps.TORB", out var isFirst);
        IsFirst = isFirst;
    }
    internal void ActivateExisting()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(2000); client.WriteByte(1);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or TimeoutException)
        { ActivationFailure = error.GetType().Name; }
    }
    internal async Task ListenAsync(Action activate)
    {
        while (!lifetime.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(lifetime.Token).ConfigureAwait(false);
                var command = new byte[1];
                if (await server.ReadAsync(command, lifetime.Token).ConfigureAwait(false) == 1 && command[0] == 1) activate();
            }
            catch (OperationCanceledException) { return; }
            catch (IOException)
            {
                try { await Task.Delay(500, lifetime.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
            }
        }
    }
    public void Dispose()
    {
        lifetime.Cancel();
        if (IsFirst) mutex.ReleaseMutex();
        mutex.Dispose(); lifetime.Dispose();
    }
}
