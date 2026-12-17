using System.IO.Pipes;
using System.Security.Principal;
namespace TORB;

internal static class Program
{
    private static string PipeName => "ConvenienceApps.TORB." + WindowsIdentity.GetCurrent().User!.Value;
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, @"Local\ConvenienceApps.TORB", out var first);
        if (!first)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                client.Connect(2000);
                client.WriteByte(1);
            }
            catch (IOException) { }
            catch (TimeoutException) { }
            return;
        }
        ApplicationConfiguration.Initialize();
        using var lifetime = new CancellationTokenSource();
        using var form = new BrowserForm();
        _ = Listen(form, lifetime.Token);
        try
        {
            Application.Run(form);
        }
        finally { lifetime.Cancel(); }
    }
    private static async Task Listen(BrowserForm form, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(token);
                var buffer = new byte[1];
                if (await server.ReadAsync(buffer, token) == 1 && buffer[0] == 1 && !form.IsDisposed && form.IsHandleCreated)
                    form.BeginInvoke(() => { if (!form.IsDisposed) { if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal; form.Show(); form.Activate(); } });
            }
            catch (OperationCanceledException) { return; }
            catch (IOException) { try { await Task.Delay(500, token); } catch (OperationCanceledException) { return; } }
            catch (InvalidOperationException) when (form.IsDisposed) { return; }
        }
    }
}
