using Microsoft.Web.WebView2.Core;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Storage.Streams;
namespace TORB.Desktop;
internal sealed partial class CssDocumentView
{
    private async Task ServeAsync(CoreWebView2WebResourceRequestedEventArgs args)
    {
        var deferral = args.GetDeferral(); var owned = session;
        try
        {
            byte[]? bytes = null; string contentType = "text/plain";
            if (owned?.Snapshot is { } snapshot)
            {
                if (args.Request.Uri == owned.Url) { bytes = Encoding.UTF8.GetBytes(snapshot.Html); contentType = "text/html; charset=utf-8"; }
                else if (snapshot.Images.TryGetValue(args.Request.Uri, out var source))
                { var image = await owned.GetImageAsync(source); bytes = image.Png; contentType = "image/png"; }
            }
            if (isDisposed || environment.Environment == null) return;
            if (owned != session || bytes == null || owned!.Token.IsCancellationRequested) { Reject(args); return; }
            var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer()); stream.Seek(0);
            if (!owned.Own(stream) || owned != session) { Reject(args); return; }
            args.Response = environment.Environment.CreateWebResourceResponse(stream, 200, "OK", "Content-Type: " + contentType + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or HttpRequestException or OperationCanceledException or ObjectDisposedException or System.Runtime.InteropServices.COMException)
        { if (!isDisposed && environment.Environment != null) Reject(args); }
        finally { deferral.Complete(); }
    }
    private void Reject(CoreWebView2WebResourceRequestedEventArgs args) => args.Response = environment.Environment!.CreateWebResourceResponse(null, 403, "Forbidden", "Cache-Control: no-store");
}
