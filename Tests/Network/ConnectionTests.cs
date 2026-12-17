using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using TORB;
internal static class ConnectionTests
{
 static int passed;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);passed++;Console.WriteLine("PASS "+name);}
 static void Pump(Task task){var clock=System.Diagnostics.Stopwatch.StartNew();while(!task.IsCompleted && clock.ElapsedMilliseconds<5000){Application.DoEvents();Thread.Sleep(1);}if(!task.IsCompleted)throw new Exception("connection test timeout");task.GetAwaiter().GetResult();}
 internal static void Run()
 {
  int starts=0;Action<string>? progress=null;TaskCompletionSource? preparation=null;
  using(var form=new BrowserForm((uri,ct,vp)=>Task.FromResult(PageParser.Parse("ok",uri.AbsoluteUri)),Path.Combine(Path.GetTempPath(),"TORB-unused-"+Guid.NewGuid()+".json"),(report,ct)=>{starts++;progress=report;preparation=new();return preparation.Task;})) {
   form.CreateControl();_=form.Reader.Handle;
   Check(form.IsReady && !form.UsesTor && starts==0 && form.FeedbackText.Contains("通常接続"),"startup is ready in normal mode without starting Tor");
   var first=form.SelectConnectionForTest(true);Check(starts==1 && form.UsesTor && !form.IsReady,"Tor starts only after explicit mode selection");
   var old=preparation!;Pump(form.SelectConnectionForTest(false));progress!("Old Tor progress");old.SetResult();Pump(first);
   Check(form.IsReady && !form.UsesTor && form.FeedbackText.Contains("通常接続"),"late Tor preparation cannot overwrite normal mode");
   var failed=form.SelectConnectionForTest(true);preparation!.SetException(new IOException("simulated failure"));Pump(failed);
   Check(form.UsesTor && !form.IsReady && form.FeedbackText.Contains("接続失敗"),"Tor failure does not silently fall back to direct traffic");
   Pump(form.SelectConnectionForTest(false));Check(form.IsReady && !form.UsesTor,"normal mode can be selected after Tor failure");
  }
  Task.Run(DirectTransport).GetAwaiter().GetResult();
  Console.WriteLine($"RESULT {passed} connection checks passed; no actual Tor or external traffic");
 }
 static async Task DirectTransport()
 {
  using var key=RSA.Create(2048);var request=new CertificateRequest("CN=TORB local direct transport test",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
  request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true,false,0,true));request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign|X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
  request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new Oid("1.3.6.1.5.5.7.3.1")},false));var san=new SubjectAlternativeNameBuilder();san.AddIpAddress(IPAddress.Loopback);request.CertificateExtensions.Add(san.Build());
  using var issued=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow.AddMinutes(30));using var certificate=X509CertificateLoader.LoadPkcs12(issued.Export(X509ContentType.Pfx),null,X509KeyStorageFlags.UserKeySet);
  using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var port=((IPEndPoint)listener.LocalEndpoint).Port;var heads=new List<string>();
  try {
   var server=Task.Run(async()=>{for(int i=0;i<2;i++){using var socket=await listener.AcceptTcpClientAsync(deadline.Token);using var tls=new SslStream(socket.GetStream());await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{ServerCertificate=certificate,EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13},deadline.Token);var head=new StringBuilder();var b=new byte[1];while(!head.ToString().EndsWith("\r\n\r\n")){await tls.ReadExactlyAsync(b,deadline.Token);head.Append((char)b[0]);if(head.Length>8192)throw new Exception("oversized test request");}heads.Add(head.ToString());var body=Encoding.UTF8.GetBytes("ok");await tls.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nSet-Cookie: secret=should-not-return\r\nContent-Length: 2\r\nConnection: close\r\n\r\n"),deadline.Token);await tls.WriteAsync(body,deadline.Token);}},deadline.Token);
   using var client=new TorWebClient((int?)null,certificate);var uri=new Uri($"https://127.0.0.1:{port}/");
   for(int i=0;i<2;i++){using var response=await client.ClientFor(uri).GetAsync(uri,deadline.Token);Check(await response.Content.ReadAsStringAsync(deadline.Token)=="ok","normal transport makes a direct HTTPS request to local test server");}
   await server;
   Check(heads.Count==2 && heads.All(h=>!h.Contains("\r\nCookie:",StringComparison.OrdinalIgnoreCase) && !h.Contains("\r\nReferer:",StringComparison.OrdinalIgnoreCase) && !h.Contains("\r\nOrigin:",StringComparison.OrdinalIgnoreCase)),"normal transport also suppresses cookies, Referer and Origin");
   Check(!UrlPolicy.Allowed(new Uri("http://example.com/")) && !UrlPolicy.Allowed(new Uri("https://127.0.0.1/")),"normal browsing retains HTTPS/public-host URL policy (local transport fixture bypasses only URL validation)");
  } finally {listener.Stop();}
 }
}
