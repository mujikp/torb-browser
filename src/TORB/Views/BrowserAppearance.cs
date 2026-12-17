using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
namespace TORB;

public sealed partial class BrowserForm
{
    private readonly AppearanceStore appearance;
    private readonly SiteRuleStore siteRules;
    private Bitmap? backgroundImage, nextBackground, readableBackdrop, vividBackdrop;
    private string[] backgroundFiles = [];
    private int backgroundIndex;
    private readonly Stopwatch backgroundClock = new();
    private readonly System.Windows.Forms.Timer backgroundTimer = new() { Interval = 50 };
    private readonly WindowsVideoPlaylist videoPlayer = new();
    private double fadeAmount;
    private bool backgroundPriority;
    private bool appearanceInitialized;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    private void ApplyTitleBar()
    {
        if (!IsHandleCreated) return;
        int dark = appearance.Current.Mode == "dark" ? 1 : 0;
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (appearance != null) ApplyTitleBar();
    }
    private ThemePalette Palette => ThemePalette.For(appearance.Current.Mode);
    private readonly Label stateBadge = new() { Text = "READY", Width = 112, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Right, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
    private readonly FlowLayoutPanel tags = new() { Name = "TagOutline", Dock = DockStyle.Top, MinimumSize = new Size(0, 42), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 4, 8, 4), WrapContents = true, AutoScroll = false };
    private Label? rulePreview;
    private readonly Label selectedTag = new() { AutoSize = false, Width = 240, Height = 32, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(6, 0, 6, 0) };
    private ListBox? ruleList;
    private string? outlineSource;
    private bool HasBackdrop => backgroundImage != null;
    private static Bitmap DecodeBackground(string path)
    {
        if (new FileInfo(path).Length > 20 * 1024 * 1024)
            throw new InvalidDataException("画像は20MB以内にしてください。");
        using var stream = File.OpenRead(path);
        using var source = Image.FromStream(stream, false, true);
        if (source.RawFormat.Guid != ImageFormat.Png.Guid && source.RawFormat.Guid != ImageFormat.Jpeg.Guid)
            throw new InvalidDataException("PNGまたはJPEG画像を選んでください。");
        if ((long)source.Width * source.Height > 40_000_000)
            throw new InvalidDataException("画像は4000万画素以内にしてください。");
        double scale = Math.Min(1, 2560d / Math.Max(source.Width, source.Height));
        var bitmap = new Bitmap(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
        using var g = Graphics.FromImage(bitmap);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(source, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
        return bitmap;
    }
    private void InitializeAppearance()
    {
        videoPlayer.Frame += fresh =>
        {
            if (IsDisposed || appearance.Current.VideoFolder == null)
            {
                fresh.Dispose();
                return;
            }
            backgroundImage?.Dispose();
            backgroundImage = fresh;
            if (!reader.TransparentBackdrop && style.Background == null)
            {
                reader.BackgroundPainter = g => DrawBackdrop(g, reader.ClientRectangle, reader, true);
                reader.TransparentBackdrop = true;
                Render();
            }
            InvalidateBackdrop();
        };
        videoPlayer.Failed += message =>
        {
            if (!servicesDisposed && !Disposing && !IsDisposed) status.Text = message;
        };
        backgroundTimer.Tick += (_, _) => AdvanceBackground();
        appearanceInitialized = true;
        ReloadBackground();
        ApplyAppearance();
    }
    private void ReloadBackground()
    {
        backgroundTimer.Stop();
        videoPlayer.Stop();
        backgroundFiles = [];
        backgroundIndex = 0;
        fadeAmount = 0;
        nextBackground?.Dispose();
        nextBackground = null;
        Bitmap? fresh = null;
        try
        {
            var value = appearance.Current;
            if (value.VideoFolder is { } video)
            {
                videoPlayer.Start(video, value.RandomOrder);
            }
            else if (value.SlideshowFolder is { } folder)
            {
                backgroundFiles = MediaFiles.List(folder, false);
                if (value.RandomOrder && backgroundFiles.Length > 0)
                    backgroundIndex = Random.Shared.Next(backgroundFiles.Length);
                fresh = TryImage(backgroundIndex);
                if (fresh == null)
                    throw new InvalidDataException("読める背景画像がありません。");
                backgroundClock.Restart();
                backgroundTimer.Start();
            }
            else if (appearance.BackgroundPath is { } file && File.Exists(file))
                fresh = DecodeBackground(file);
            backgroundImage?.Dispose();
            backgroundImage = fresh;

        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { fresh?.Dispose();  status.Text = e.Message; }
        InvalidateBackdrop();
    }
    private Bitmap? TryImage(int index)
    {
        if (backgroundFiles.Length == 0)
            return null;
        for (var n = 0; n < backgroundFiles.Length; n++)
        {
            var at = (index + n) % backgroundFiles.Length;
            try
            {
                var image = DecodeBackground(backgroundFiles[at]);
                backgroundIndex = at;
                return image;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return null;
    }
    private void AdvanceBackground()
    {
        var value = appearance.Current;
        var elapsed = backgroundClock.Elapsed.TotalSeconds;
        if (elapsed < value.HoldSeconds || backgroundFiles.Length < 2)
            return;
        if (nextBackground == null)
        {
            var next = MediaFiles.Next(backgroundIndex, backgroundFiles.Length, value.RandomOrder);
            nextBackground = TryImage(next);
            if (nextBackground == null)
            {
                backgroundClock.Restart();
                return;
            }
        }
        fadeAmount = Math.Clamp((elapsed - value.HoldSeconds) / value.FadeSeconds, 0, 1);
        if (fadeAmount >= 1)
        {
            backgroundImage?.Dispose();
            backgroundImage = nextBackground;
            nextBackground = null;
            fadeAmount = 0;
            backgroundClock.Restart();
        }
        InvalidateBackdrop();
    }
    private void InvalidateBackdrop()
    {
        if (!appearanceInitialized || Disposing || IsDisposed)
            return;
        readableBackdrop?.Dispose();
        readableBackdrop = null;
        vividBackdrop?.Dispose();
        vividBackdrop = null;
        Invalidate();
        if (reader.Visible)
        {
            reader.Parent?.Invalidate();
            reader.Invalidate();
        }
        foreach (Control panel in Controls.Find("SettingsPanel", true))
        if (panel.Visible)
            panel.Invalidate();
    }
    internal void DrawBackdrop(Graphics g, Rectangle bounds, Control? relative = null, bool menu = false)
    {
        if (!appearanceInitialized || Disposing || IsDisposed)
        {
            using var solid = new SolidBrush(Palette.Chrome);
            g.FillRectangle(solid, bounds);
            return;
        }
        if (relative == null && menu)
        {
            DrawBackdropRaw(g, bounds, null, true);
            return;
        }
        bool readable = menu || !backgroundPriority;
        ref Bitmap? cache = ref (readable ? ref readableBackdrop : ref vividBackdrop);
        if (cache == null || cache.Width != ClientSize.Width || cache.Height != ClientSize.Height)
        {
            cache?.Dispose();
            cache = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
            using var graphics = Graphics.FromImage(cache);
            DrawBackdropRaw(graphics, ClientRectangle, null, readable);
        }
        var offset = relative == null ? Point.Empty : PointToClient(relative.PointToScreen(Point.Empty));
        g.DrawImageUnscaled(cache, -offset.X, -offset.Y);
    }
    private void DrawBackdropRaw(Graphics g, Rectangle bounds, Control? relative = null, bool menu = false)
    {
        var p = Palette;
        var saved = g.Save();
        if (relative != null)
        {
            var origin = PointToClient(relative.PointToScreen(Point.Empty));
            g.TranslateTransform(-origin.X, -origin.Y);
        }
        var area = relative == null ? bounds : ClientRectangle;
        using (var solid = new SolidBrush(p.Chrome))
            g.FillRectangle(solid, area);
        void ImageLayer(Image image, double alpha)
        {
            double scale = Math.Max(area.Width / (double)image.Width, area.Height / (double)image.Height);
            var dest = new Rectangle(area.X + (area.Width - (int)(image.Width * scale)) / 2, area.Y + (area.Height - (int)(image.Height * scale)) / 2, (int)(image.Width * scale), (int)(image.Height * scale));
            using var attr = new ImageAttributes();
            var matrix = new ColorMatrix { Matrix33 = (float)alpha };
            attr.SetColorMatrix(matrix);
            g.DrawImage(image, dest, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attr);
        }
        if (backgroundImage != null)
            ImageLayer(backgroundImage, 1);
        if (nextBackground != null)
            ImageLayer(nextBackground, fadeAmount);
        var opacity = backgroundPriority && !menu ? .18 : appearance.Current.MenuOpacity;
        using (var scrim = new SolidBrush(Color.FromArgb((int)(opacity * 255), p.Chrome)))
            g.FillRectangle(scrim, area);
        g.Restore(saved);
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (appearanceInitialized)
            DrawBackdrop(e.Graphics, ClientRectangle);
        else
            base.OnPaintBackground(e);
    }
    private sealed class ThemePanel(BrowserForm owner) : Panel
    {
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            owner.DrawBackdrop(e.Graphics, ClientRectangle, this, true);
            using var border = new Pen(owner.Palette.Border);
            e.Graphics.DrawRectangle(border, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        }
    }
    private sealed class ThemeMenuRenderer(BrowserForm owner) : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => owner.DrawBackdrop(e.Graphics, e.ToolStrip.ClientRectangle, menu: true);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(owner.Palette.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected)
            {
                using var brush = new SolidBrush(owner.Palette.Selection);
                e.Graphics.FillRectangle(brush, new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2));
            }
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? owner.Palette.Text : owner.Palette.Muted;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = owner.Palette.Text;
            base.OnRenderArrow(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) => TextRenderer.DrawText(e.Graphics, "✓", e.Item.Font, e.ImageRectangle, owner.Palette.Text);
    }
    private void ThemeMenu(ContextMenuStrip menu)
    {
        menu.Renderer = new ThemeMenuRenderer(this);
        menu.ForeColor = Palette.Text;
        menu.BackColor = Palette.Chrome;
    }
    private void ApplyAppearance()
    {
        var p = Palette;
        ApplyTitleBar();
        void Visit(Control control)
        {
            if (control == reader)
            {
                reader.BackColor = p.Surface;
                reader.ForeColor = p.Text;
                return;
            }
            if (control is TextBoxBase or ComboBox or ListBox or NumericUpDown)
            {
                control.BackColor = p.Surface;
                control.ForeColor = p.Text;
            }
            else if (control is Button button)
            {
                button.BackColor = p.Chrome;
                button.ForeColor = p.Text;
                button.FlatAppearance.MouseOverBackColor = p.Selection;
            }
            else
            {
                control.ForeColor = p.Text;
                if (control is Label or Panel or TableLayoutPanel or FlowLayoutPanel or PictureBox)
                    control.BackColor = Color.Transparent;
            }
            foreach (Control child in control.Controls)
                Visit(child);
        }
        BackColor = p.Chrome;
        foreach (Control c in Controls)
            Visit(c);
        status.BackColor = p.Chrome;
        activityText.Parent!.BackColor = p.Chrome;
        stateBadge.BackColor = p.Chrome;
        reader.Visible = !backgroundPriority;
        reader.BackgroundPainter = g => DrawBackdrop(g, reader.ClientRectangle, reader, true);
        reader.TransparentBackdrop = HasBackdrop && style.Background == null;
        tip.BackColor = p.Surface;
        tip.ForeColor = p.Text;
        Render();
        InvalidateBackdrop();
    }
    private ReadingStyle EffectiveStyle()
    {
        var p = Palette;
        var selected = new ReadingStyle { FontFamily = style.FontFamily, FontSize = style.FontSize, LetterSpacing = style.LetterSpacing, LineHeight = style.LineHeight, TextColor = style.TextColor ?? p.Text, Background = style.Background ?? p.Surface, StrongColor = style.StrongColor ?? p.Text, LinkColor = style.LinkColor ?? p.Link };
        for (var i = 0; i < 6; i++)
            selected.HeadingColors[i] = style.HeadingColors[i] ?? p.Text;
        return selected;
    }
    private void DisposeAppearance()
    {
        appearanceInitialized = false;
        reader.StopBackdrop();
        backgroundTimer.Stop();
        backgroundTimer.Dispose();
        videoPlayer.Dispose();
        backgroundImage?.Dispose();
        backgroundImage = null;
        nextBackground?.Dispose();
        nextBackground = null;
        readableBackdrop?.Dispose();
        readableBackdrop = null;
        vividBackdrop?.Dispose();
        vividBackdrop = null;
    }
}
