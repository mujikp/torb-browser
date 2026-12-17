using System.Drawing.Text;
using System.Diagnostics;

namespace BaselineVersion;
using TORB;

public sealed partial class BrowserForm : Form
{
    private readonly TextBox address = new() { Width = 540, PlaceholderText = "URL または DuckDuckGo検索" };
    private readonly RichTextBox reader = new() { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false, EnableAutoDragDrop = false, HideSelection = false };
    private readonly Label status = new() { AutoSize = true, Text = "Torを準備しています。" };
    private readonly ReadingStyle style = new();
    private readonly TorSession tor = new();
    private readonly TorWebClient web = new(TorSession.SocksPort);
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? loading;
    private readonly List<string> history = [];
    private int historyIndex = -1;
    private bool ready = false;
    private TextPage? page;
    private RtfPage? rendered;
    private readonly ToolTip tip = new();
    private Point mouseDown;
    private readonly BookmarkStore bookmarks = new(Path.Combine(AppContext.BaseDirectory, "data", "bookmarks.json"));
    private readonly Bitmap brandLogo = BrandAssets.LoadLogo();
    private readonly Icon brandIcon = BrandAssets.LoadIcon();
    private Button? bookmarkStar;

    internal event Action<string>? NavigationReached;
    public BrowserForm()
    {
        Text = "TORB"; Width = 1180; Height = 850; MinimumSize = new(800, 540);
        Icon = brandIcon;
        Font = new("Yu Gothic UI", 10);
        BuildLayout();
        // Baseline test disables only real Tor startup. Rendering and mouse handlers are unchanged.
        FormClosed += (_, _) => { lifetime.Cancel(); loading?.Cancel(); web.Dispose(); tor.Dispose(); tip.Dispose(); lifetime.Dispose(); brandLogo.Dispose(); brandIcon.Dispose(); };
    }
    private string? LinkAt(Point location)
    {
        var index = reader.GetCharIndexFromPosition(location);
        var pos = reader.GetPositionFromCharIndex(index);
        if (Math.Abs(pos.Y - location.Y) > reader.Font.Height * 3 || location.X < pos.X - 3) return null;
        return rendered?.Links.FirstOrDefault(x => index >= x.Start && index < x.Start + x.Length)?.Url;
    }
    private void GoHistory(int delta)
    {
        var next = historyIndex + delta;
        if (next < 0 || next >= history.Count) return;
        _ = Navigate(history[next], next);
    }
    private async Task Navigate(string value, int? existing = null)
    {
        NavigationReached?.Invoke(value);
        if (!ready) { status.Text = "Torの準備完了を待ってください。"; return; }
        loading?.Cancel(); var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); loading = request;
        var timer = Stopwatch.StartNew(); status.Text = "Tor経由で取得しています。";
        try
        {
            var viewport = new Size(Math.Max(1, reader.ClientSize.Width * 96 / reader.DeviceDpi), Math.Max(1, reader.ClientSize.Height * 96 / reader.DeviceDpi));
            var result = await web.GetAsync(BrowserInput.Resolve(value), request.Token, viewport);
            request.Token.ThrowIfCancellationRequested();
            if (IsDisposed) return;
            page = result; address.Text = result.Url;
            RefreshBookmarkStar();
            if (existing is { } at) historyIndex = at;
            else { history.RemoveRange(historyIndex + 1, history.Count - historyIndex - 1); history.Add(result.Url); historyIndex = history.Count - 1; }
            Text = string.IsNullOrEmpty(result.Title) ? "TORB" : result.Title + " · TORB";
            var blocked = result.BlockedHttpResources > 0 ? $" · HTTP埋め込み{result.BlockedHttpResources}件を遮断" : "";
            Render(); status.Text = $"Tor接続 · HTTPS · {timer.Elapsed.TotalSeconds:F1}秒 · {result.Spans.Sum(x => x.Text.Length):N0}文字{blocked}";
            if (BrowserInput.GoogleRequiresJavaScript(result)) status.Text = "GoogleがJavaScriptを要求しています。JS無効のため検索結果を表示できません。";
        }
        catch (OperationCanceledException) { if (loading == request && !IsDisposed) status.Text = "読み込みを停止しました。"; }
        catch (InvalidDataException e) { if (loading == request && !IsDisposed) status.Text = e.Message; }
        catch (HttpRequestException e) when (AuthenticationFailure(e)) { if (loading == request && !IsDisposed) status.Text = "証明書を確認できないため接続を遮断しました。"; }
        catch { if (loading == request && !IsDisposed) status.Text = "ページを取得できません。Tor接続とURLを確認してください。"; }
        finally { if (loading == request) loading = null; request.Dispose(); }
    }
    private static bool AuthenticationFailure(Exception e) => e is System.Security.Authentication.AuthenticationException || (e.InnerException != null && AuthenticationFailure(e.InnerException));
    private void Render()
    {
        reader.BackColor = style.Background ?? page?.Background ?? Color.White;
        if (reader.Parent != null) reader.Parent.BackColor = reader.BackColor;
        if (page == null) return;
        var start = reader.SelectionStart;
        rendered = ReadingRenderer.Render(page, style);
        reader.Rtf = rendered.Rtf;
        reader.Select(Math.Min(start, reader.TextLength), 0);
    }
}
