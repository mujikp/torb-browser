using System.Drawing;
using System.Runtime.InteropServices;

namespace TORB;

// RichEdit lays out the glyphs AND supplies EN_LINK for that exact layout.
internal sealed partial class LinkReader : RichTextBox
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowStyle(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowStyle(IntPtr window, int index, int value);
    [DllImport("user32.dll")] private static extern bool InvalidateRect(IntPtr window, IntPtr rectangle, bool erase);
    internal void DetachCallbacks()
    {
        LinkActivated = null;
        LinkHovered = null;
        StopRequested = null;
        ViewportChanged = null;
    }
    internal void StopBackdrop()
    {
        canvas?.Dispose();
        canvas = null;
        BackgroundPainter = null;
        DisposeGlyphBuffers();
        transparentBackdrop = false;
    }
    internal Action<Graphics>? BackgroundPainter;
    private bool transparentBackdrop;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool TransparentBackdrop
    {
        get => transparentBackdrop; set
        {
            if (transparentBackdrop == value)
                return;
            transparentBackdrop = value;
            UpdateCanvas();
            InvalidateGlyphs();
        }
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= 0x06000000; // Clip children and opaque sibling presentation surfaces.

            return cp;
        }
    }
    private IReadOnlyList<LinkRange> links = [];
    private LinkRange? pressed, hovered, keyboard, nativeHit;
    private Point pressedAt;
    private bool probing;
    internal event Action<string>? LinkActivated;
    internal event Action<string?>? LinkHovered;
    internal event Action? StopRequested;
    internal event Action? ViewportChanged;
    internal int FirstVisibleLine => (int)SendMessage(Handle, 0x00ce, IntPtr.Zero, IntPtr.Zero);
    internal void ScrollToLine(int line) => SendMessage(Handle, 0x00b6, IntPtr.Zero, (IntPtr)(line - FirstVisibleLine));
    internal LinkRange? PressedLink => pressed;
    internal LinkRange? KeyboardLink => keyboard;

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public IntPtr Window; public UIntPtr Id; public int Code;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct NativeLink
    {
        public Header Header; public uint Message; public UIntPtr WParam; public IntPtr LParam; public int Start, End;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    private static Point MousePoint(IntPtr value)
    {
        long p = value.ToInt64();
        return new((short)(p & 0xffff), (short)((p >> 16) & 0xffff));
    }
    private static IntPtr Packed(Point point) => (IntPtr)((point.Y << 16) | (point.X & 0xffff));

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        EnableNativeNotifications();
    }
    private void EnableNativeNotifications()
    {
        long mask = SendMessage(Handle, 0x043b, IntPtr.Zero, IntPtr.Zero).ToInt64();
        SendMessage(Handle, 0x0445, IntPtr.Zero, (IntPtr)(mask | 0x04000000)); // ENM_LINK
        SendMessage(Handle, 0x04cc, (IntPtr)32, (IntPtr)32); // SES_NOFOCUSLINKNOTIFY
    }
    private bool isUpdatingDocument;
    internal void BeginDocumentUpdate()
    {
        isUpdatingDocument = true;
        SendMessage(Handle, 0x000b, IntPtr.Zero, IntPtr.Zero);
    }
    internal void EndDocumentUpdate()
    {
        isUpdatingDocument = false;
        SendMessage(Handle, 0x000b, (IntPtr)1, IntPtr.Zero);
        InvalidateGlyphs();
        ViewportChanged?.Invoke();
    }
    internal void SetLinks(IReadOnlyList<LinkRange> value)
    {
        links = value;
        pressed = hovered = keyboard = nativeHit = null;
        EnableNativeNotifications();
        int savedStart = SelectionStart, savedLength = SelectionLength;
        var format = Marshal.AllocHGlobal(116);
        SendMessage(Handle, 0x000b, IntPtr.Zero, IntPtr.Zero);
        try
        {
            for (int i = 0; i < 116; i++)
                Marshal.WriteByte(format, i, 0);
            Marshal.WriteInt32(format, 0, 116);
            Marshal.WriteInt32(format, 4, 0x20); // CFM_LINK only
            SelectAll();
            SendMessage(Handle, 0x0444, (IntPtr)1, format); // Clear inherited link metadata.
            Marshal.WriteInt32(format, 8, 0x20); // CFE_LINK
            foreach (var link in links)
            {
                if (link.Start < 0 || link.Start >= TextLength || link.Length <= 0)
                    continue;
                Select(link.Start, Math.Min(link.Length, TextLength - link.Start));
                var color = SelectionColor;
                Marshal.WriteInt32(format, 4, color.IsEmpty ? 0x20 : 0x40000020);
                if (!color.IsEmpty)
                    Marshal.WriteInt32(format, 20, ColorTranslator.ToWin32(color));
                SendMessage(Handle, 0x0444, (IntPtr)1, format);
            }
            Select(Math.Min(savedStart, TextLength), Math.Min(savedLength, Math.Max(0, TextLength - savedStart)));
        }
        finally { Marshal.FreeHGlobal(format); if (!isUpdatingDocument) { SendMessage(Handle, 0x000b, (IntPtr)1, IntPtr.Zero); Invalidate(); } }
    }
    private LinkRange? ResolveNative(int start, int end, Point point)
    {
        var candidates = links.Where(l => l.Start < end && l.Start + l.Length > start).ToArray();
        if (candidates.Length == 0)
            return null;
        if (candidates.Select(l => l.Url).Distinct().Count() == 1)
            return candidates[0];
        // Adjacent anchors can share a CFE_LINK run. Resolve its native character,
        // never expand one link's rectangle over another anchor.
        int index = GetCharIndexFromPosition(point);
        var exact = candidates.Where(l => index >= l.Start && index < l.Start + l.Length).ToArray();
        return exact.Length == 1 ? exact[0] : null;
    }
    internal LinkRange? HitTestLink(Point point)
    {
        if (!ClientRectangle.Contains(point) || TextLength == 0 || links.Count == 0)
            return null;
        bool previousProbe = probing;
        var previousHit = nativeHit;
        probing = true;
        try
        {
            SendMessage(Handle, 0x0200, IntPtr.Zero, Packed(new Point(-30000, -30000)));
            nativeHit = null;
            SendMessage(Handle, 0x0200, IntPtr.Zero, Packed(point));
            return nativeHit;
        }
        finally { probing = previousProbe; nativeHit = previousHit; }
    }
    internal Cursor CursorAt(Point point) => HitTestLink(point) == null ? Cursors.IBeam : Cursors.Hand;

    // Diagnostic support only: sample the native engine, not estimated font metrics.
    // Production hover/activation/painting never calls this helper.
    internal Rectangle SegmentBounds(LinkRange link, int line)
    {
        int first = GetFirstCharIndexFromLine(line);
        if (first < 0)
            return Rectangle.Empty;
        int next = GetFirstCharIndexFromLine(line + 1);
        int start = Math.Max(first, link.Start), end = Math.Min(next < 0 ? TextLength : next, link.Start + link.Length);
        while (end > start && Text[end - 1] is '\r' or '\n')
            end--;
        if (start >= end)
            return Rectangle.Empty;
        var left = GetPositionFromCharIndex(start);
        var last = GetPositionFromCharIndex(end - 1);
        var after = GetPositionFromCharIndex(end);
        int right = after.Y == last.Y && after.X > last.X ? after.X : Math.Min(ClientSize.Width, last.X + Math.Max(1, ClientSize.Width / 30));
        int x = Math.Clamp((left.X + right) / 2, 0, Math.Max(0, ClientSize.Width - 1));
        int minY = Math.Max(0, left.Y), maxY = next < 0 ? ClientSize.Height : Math.Min(ClientSize.Height, GetPositionFromCharIndex(next).Y);
        int top = -1, bottom = -1;
        for (int y = minY; y < maxY; y++)
        {
            if (HitTestLink(new Point(x, y))?.Url == link.Url)
            {
                if (top < 0)
                    top = y;
                bottom = y + 1;
            }
        }
        return top < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left.X, top, right, bottom);
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = null;
        LinkHovered?.Invoke(null);
        base.OnMouseLeave(e);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        pressed = e.Button == MouseButtons.Left && e.Clicks == 1 ? HitTestLink(e.Location) : null;
        pressedAt = e.Location;
        if (pressed != null)
        {
            Focus();
            Select(pressed.Start, pressed.Length);
            InvalidateGlyphs();
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        var down = pressed;
        pressed = null;
        base.OnMouseUp(e);
        var drag = SystemInformation.DragSize;
        if (e.Button == MouseButtons.Left && down != null && down.Url == HitTestLink(e.Location)?.Url && Math.Abs(e.X - pressedAt.X) < drag.Width / 2 && Math.Abs(e.Y - pressedAt.Y) < drag.Height / 2)
        {
            keyboard = down;
            LinkActivated?.Invoke(down.Url);
        }
    }
    internal bool HandleLinkKey(Keys key)
    {
        if (key == Keys.Escape)
        {
            StopRequested?.Invoke();
            return true;
        }
        if (key is Keys.Tab or (Keys.Shift | Keys.Tab))
        {
            int index = keyboard == null ? (key == Keys.Tab ? -1 : links.Count) : links.ToList().IndexOf(keyboard);
            index += key == Keys.Tab ? 1 : -1;
            if (index < 0 || index >= links.Count)
            {
                keyboard = null;
                return false;
            }
            keyboard = links[index];
            Select(keyboard.Start, keyboard.Length);
            ScrollToCaret();
            return true;
        }
        if (key == Keys.Enter && keyboard != null)
        {
            LinkActivated?.Invoke(keyboard.Url);
            return true;
        }
        return false;
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => HandleLinkKey(keyData) || base.ProcessCmdKey(ref msg, keyData);
    protected override void WndProc(ref Message m)
    {
        if (TryHandleBufferedScroll(ref m))
            return;
        if (transparentBackdrop && BackgroundPainter != null)
        {
            if (m.Msg == 0x14)
            {
                m.Result = (IntPtr)1;
                return;
            }
            if (m.Msg == 0x0f)
            {
                if (isScrolling)
                {
                    ValidateRect(Handle, IntPtr.Zero);
                    m.Result = IntPtr.Zero;
                    return;
                }
                if (canvas is { Visible: true })
                {
                    ValidateRect(Handle, IntPtr.Zero);
                    canvas.Invalidate(false);
                    canvas.Update();
                    m.Result = IntPtr.Zero;
                    return;
                }
                PaintBufferedWindow();
                return;
            }
            if (m.Msg == 0x318 && m.WParam != IntPtr.Zero)
            {
                DrawBufferedFrame(m.WParam);
                m.Result = IntPtr.Zero;
                return;
            }
        }
        if (m.Msg == 0x204e && m.LParam != IntPtr.Zero)
        {
            var header = Marshal.PtrToStructure<Header>(m.LParam);
            if (header.Code == 0x070b)
            {
                var notification = Marshal.PtrToStructure<NativeLink>(m.LParam);
                if (notification.Message == 0x0200)
                    nativeHit = ResolveNative(notification.Start, notification.End, MousePoint(notification.LParam));
            }
        }
        if (m.Msg is 0x0201 or 0x0203)
        {
            var point = MousePoint(m.LParam);
            if (HitTestLink(point) != null)
            {
                OnMouseDown(new MouseEventArgs(MouseButtons.Left, m.Msg == 0x0203 ? 2 : 1, point.X, point.Y, 0));
                Capture = true;
                m.Result = IntPtr.Zero;
                return;
            }
        }
        if (m.Msg == 0x0202 && pressed != null)
        {
            var point = MousePoint(m.LParam);
            try
            {
                OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0));
            }
            finally { Capture = false; }
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == 0x0200)
        {
            nativeHit = null;
            base.WndProc(ref m);
            if (!probing)
            {
                var hit = HitTestLink(MousePoint(m.LParam));
                if (hovered != hit)
                {
                    hovered = hit;
                    LinkHovered?.Invoke(hovered?.Url);
                }
            }
            return;
        }
        if (m.Msg == 0x20 && (m.LParam.ToInt64() & 0xffff) == 1)
        {
            Cursor.Current = CursorAt(PointToClient(MousePosition));
            m.Result = (IntPtr)1;
            return;
        }
        // Native RichEdit owns glyph hit regions and focus painting.
        base.WndProc(ref m);
    }
}
