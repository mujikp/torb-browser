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
    private int backdropVersion, vividVersion = -1, readableVersion = -1;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    private void ApplyTitleBar()
    {
        if (!IsHandleCreated)
            return;
        int dark = appearance.Current.Mode == "dark" ? 1 : 0;
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            // Transparent RichEdit and the changing video canvas must be presented as one window hierarchy.
            parameters.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
            return parameters;
        }
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (appearance != null)
            ApplyTitleBar();
    }
    private ThemePalette Palette => ThemePalette.For(appearance.Current.Mode);
    private readonly Label stateBadge = new BackdropLabel() { Text = "READY", Width = 112, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Right, Font = new Font("Segoe UI", 9, FontStyle.Bold) };
    private readonly FlowLayoutPanel tags = new BackdropFlowLayoutPanel() { Name = "TagOutline", Dock = DockStyle.Top, MinimumSize = new Size(0, 34), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10, 1, 10, 3), WrapContents = false, AutoScroll = false };
    private Label? rulePreview;
    private ListBox? ruleList;
    private bool HasBackdrop => backgroundImage != null && ((appearance.Current.VideoFile != null || appearance.Current.VideoFolder != null) ? appearance.Current.ShowBackgroundVideos : appearance.Current.ShowBackgroundImages);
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
        DoubleBuffered = true;
        videoPlayer.Frame += fresh =>
        {
            if (IsDisposed || (appearance.Current.VideoFolder == null && appearance.Current.VideoFile == null))
            {
                fresh.Dispose();
                return;
            }
            backgroundImage?.Dispose();
            backgroundImage = fresh;
            if (!reader.TransparentBackdrop)
            {
                reader.BackgroundPainter = g => DrawBackdrop(g, reader.ClientRectangle, reader);
                reader.TransparentBackdrop = true;
                Render();
            }
            InvalidateBackdrop();
        };
        videoPlayer.Failed += message =>
        {
            if (!servicesDisposed && !Disposing && !IsDisposed)
                status.Text = message;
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
            videoPlayer.SetMuted(value.IsBackgroundMuted);
            videoPlayer.SetVisualEnabled(value.ShowBackgroundVideos);
            if (value.VideoFile is { } singleVideo)
            {
                videoPlayer.StartFile(singleVideo);
            }
            else if (value.VideoFolder is { } video)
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { fresh?.Dispose(); status.Text = e.Message; }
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
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { }
        }
        return null;
    }
    private void AdvanceBackground()
    {
        var value = appearance.Current;
        var elapsed = backgroundClock.Elapsed.TotalSeconds;
        if (!value.ShowBackgroundImages || elapsed < value.HoldSeconds || backgroundFiles.Length < 2)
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
        backdropVersion++;
        Invalidate();
        void Visit(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                if (!control.Visible)
                    continue;
                if (control == reader)
                    reader.InvalidateBackdropFrame();
                else if (control is IBackdropSurface)
                    control.Invalidate(false);
                Visit(control);
            }
        }
        Visit(this);
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (appearanceInitialized)
            InvalidateBackdrop();
    }
    internal void DrawSurfaceBackdrop(Graphics graphics, Control control, double opacity)
    {
        DrawBackdrop(graphics, control.ClientRectangle, control);
        for (var parent = control.Parent; parent != null && parent != this; parent = parent.Parent)
        {
            var inherited = parent switch
            {
                BackdropPanel panel => panel.SurfaceOpacity,
                BackdropTableLayoutPanel table => table.SurfaceOpacity,
                BackdropFlowLayoutPanel flow => flow.SurfaceOpacity,
                _ => 0
            };
            opacity = 1 - (1 - opacity) * (1 - inherited);
        }
        if (opacity > 0)
        {
            using var shade = new SolidBrush(Color.FromArgb((int)(Math.Clamp(opacity, 0, 1) * 255), Palette.Chrome));
            graphics.FillRectangle(shade, control.ClientRectangle);
        }
    }
    internal void DrawBackdrop(Graphics graphics, Rectangle bounds, Control? relative = null, bool menu = false)
    {
        if (!appearanceInitialized || Disposing || IsDisposed || ClientSize.Width < 1 || ClientSize.Height < 1)
        {
            using var solid = new SolidBrush(Palette.Chrome);
            graphics.FillRectangle(solid, bounds);
            return;
        }
        ref Bitmap? cache = ref (menu ? ref readableBackdrop : ref vividBackdrop);
        ref int version = ref (menu ? ref readableVersion : ref vividVersion);
        if (cache == null || cache.Size != ClientSize)
        {
            cache?.Dispose();
            cache = new Bitmap(ClientSize.Width, ClientSize.Height);
            version = -1;
        }
        if (version != backdropVersion)
        {
            using var target = Graphics.FromImage(cache);
            DrawBackdropRaw(target, ClientRectangle, null, menu);
            version = backdropVersion;
        }
        var offset = relative == null ? Point.Empty : PointToClient(relative.PointToScreen(Point.Empty));
        graphics.DrawImageUnscaled(cache, -offset.X, -offset.Y);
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
            attr.SetWrapMode(WrapMode.TileFlipXY);
            var matrix = new ColorMatrix { Matrix33 = (float)alpha };
            attr.SetColorMatrix(matrix);
            g.DrawImage(image, dest, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attr);
        }
        if (HasBackdrop && backgroundImage != null)
            ImageLayer(backgroundImage, 1);
        if (HasBackdrop && nextBackground != null)
            ImageLayer(nextBackground, fadeAmount);
        var opacity = menu ? appearance.Current.MenuOpacity : 0;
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
    private sealed class ThemeMenuRenderer(BrowserForm owner) : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => owner.DrawBackdrop(e.Graphics, e.ToolStrip.ClientRectangle, e.ToolStrip, menu: true);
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
            if (control is PageVideoView video)
            {
                video.ApplyTheme(p);
                return;
            }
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
                button.BackColor = Color.Transparent;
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
        status.BackColor = activityText.Parent!.BackColor = stateBadge.BackColor = Color.Transparent;
        reader.Visible = !backgroundPriority;
        reader.BackgroundPainter = g => DrawBackdrop(g, reader.ClientRectangle, reader);
        reader.TransparentBackdrop = HasBackdrop;
        reader.TextShadowOpacity = appearance.Current.MenuOpacity;
        RefreshBackgroundControls();
        RefreshPriorityButton();
        tip.BackColor = p.Surface;
        tip.ForeColor = p.Text;
        Render();
        InvalidateBackdrop();
    }
    private ReadingStyle EffectiveStyle()
    {
        var p = Palette;
        var selected = new ReadingStyle { FontFamily = style.FontFamily, FontSize = style.FontSize, LetterSpacing = style.LetterSpacing, LineHeight = style.LineHeight, TextColor = style.TextColor ?? (page?.IsCssEnabled == true ? null : p.Text), Background = style.Background ?? (page?.IsCssEnabled == true ? null : p.Surface), StrongColor = style.StrongColor ?? (page?.IsCssEnabled == true ? null : p.Text), LinkColor = style.LinkColor ?? (page?.IsCssEnabled == true ? null : p.Link) };
        for (var i = 0; i < 6; i++)
            selected.HeadingColors[i] = style.HeadingColors[i] ?? (page?.IsCssEnabled == true ? null : p.Text);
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
