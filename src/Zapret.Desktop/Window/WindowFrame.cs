using System.Drawing.Drawing2D;

namespace Zapret;

internal sealed partial class MainWindow
{
    // Кнопки окна остаются доступными даже при открытом диалоге в WebView2.
    static readonly Color BarColor = Color.FromArgb(18, 22, 28);
    static readonly Color FrameLine = Color.FromArgb(38, 45, 54);
    readonly CaptionButton minimize = new(false), close = new(true);
    readonly ToolTip windowTips = new() { InitialDelay = 450, ReshowDelay = 150 };
    bool frameReady, dialogOpen;
    static readonly Color DialogShade = Color.FromArgb(181,4,7,12); // Цвет и прозрачность должны совпадать с dialog::backdrop в ui/style.css.
    void SetDialogOpen(bool open)
    {
        if (dialogOpen == open) return;
        dialogOpen = open;
        Invalidate();
    }

    int Px(int units) => (int)Math.Round(units * DeviceDpi / 96d);
    int TitleHeight => Px(48);
    int Grip => Px(4);
    int CornerRadius => Px(16);

    void SetUpFrame()
    {
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        MinimizeBox = true;
        DoubleBuffered = true;
        ResizeRedraw = true;
        minimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
        close.Click += (_, _) => Close();
        windowTips.SetToolTip(minimize, "Свернуть");
        windowTips.SetToolTip(close, "Закрыть (Alt+F4)");
        Disposed += (_, _) => windowTips.Dispose();
        Controls.AddRange([minimize, close]);
        frameReady = true;
        ScaleFrame();
        DpiChanged += (_, _) => ScaleFrame();
    }

    void ScaleFrame()
    {
        Padding = new Padding(Grip, TitleHeight, Grip, Grip);
        PerformLayout();
        UpdateCorners();
        Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!frameReady || WindowState == FormWindowState.Minimized) return;
        int right = ClientSize.Width - Px(10);
        close.SetBounds(right-Px(40),Px(8),Px(40),Px(32));
        minimize.SetBounds(right-Px(82),Px(8),Px(40),Px(32));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!frameReady || ClientSize.Width < 2 || ClientSize.Height < 2) return;
        var g = e.Graphics;
        using var fill = new SolidBrush(BarColor);
        using var separator = new Pen(FrameLine);
        // Продлеваем фон боковой панели до края окна. Ширину сверяем с медиазапросами в ui/style.css.
        int viewport = ClientSize.Width - 2*Grip;
        int sidebar = Px(viewport <= Px(880) ? 74 : viewport <= Px(1000) ? 184 : 218);
        g.FillRectangle(fill,0,TitleHeight,Grip+sidebar,ClientSize.Height-TitleHeight);
        using var divider = new SolidBrush(Color.FromArgb(34,39,48));
        g.FillRectangle(divider,Grip+sidebar-1,ClientSize.Height-Grip,1,Grip);
        if (dialogOpen)
        {
            using var shade = new SolidBrush(DialogShade);
            g.FillRectangle(shade,0,TitleHeight,ClientSize.Width,ClientSize.Height-TitleHeight);
        }
        g.FillRectangle(fill,0,0,ClientSize.Width,TitleHeight);
        g.DrawLine(separator,0,TitleHeight-1,ClientSize.Width,TitleHeight-1);
        if (Icon != null) g.DrawIcon(Icon,new Rectangle(Px(19),Px(12),Px(24),Px(24)));
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        using var nameFont = new Font("Segoe UI",Px(15),FontStyle.Bold,GraphicsUnit.Pixel);
        using var versionFont = new Font("Segoe UI",Px(11),FontStyle.Regular,GraphicsUnit.Pixel);
        int start = Px(53);
        int labelWidth = TextRenderer.MeasureText(g,Text,nameFont,new Size(Px(300),TitleHeight),
            flags & ~TextFormatFlags.EndEllipsis).Width + Px(2);
        TextRenderer.DrawText(g,Text,nameFont,new Rectangle(start,0,labelWidth,TitleHeight),
            Color.FromArgb(240,245,249),flags);
        string version = "v" + AppUpdates.Current;
        int width = TextRenderer.MeasureText(g,version,versionFont,new Size(Px(180),TitleHeight),flags).Width + Px(16);
        var badge = new Rectangle(start + labelWidth + Px(11), (TitleHeight-Px(22))/2, width, Px(22));
        using var tint = new SolidBrush(Color.FromArgb(25,41,37));
        using var edge = new Pen(Color.FromArgb(50,66,63));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillRoundedRectangle(tint,badge,new Size(Px(12),Px(12)));
        g.DrawRoundedRectangle(edge,badge,new Size(Px(12),Px(12)));
        TextRenderer.DrawText(g,version,versionFont,badge,Color.FromArgb(131,215,190),flags | TextFormatFlags.HorizontalCenter);
    }

    const int HtCaption = 2;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp=base.CreateParams;
            cp.Style |= 0x00020000; // WS_MINIMIZEBOX позволяет восстановить окно с панели задач.
            cp.Style &= ~0x00010000; // Отключаем разворачивание окна (WS_MAXIMIZEBOX).
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))
        {
            const int borderColor = 34; // Цвет системной рамки (DWMWA_BORDER_COLOR).
            int none = unchecked((int)0xFFFFFFFE); // Скрываем системную рамку (DWMWA_COLOR_NONE).
            DwmSetWindowAttribute(Handle,borderColor,ref none,sizeof(int));
        }
        UpdateCorners();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateCorners();
    }

    void UpdateCorners()
    {
        if (!frameReady || !IsHandleCreated || WindowState != FormWindowState.Normal ||
            ClientSize.Width <= 2*CornerRadius || ClientSize.Height <= 2*CornerRadius) return;
        using var shape = new GraphicsPath();
        // Размер дуги в AddRoundedRectangle задаётся диаметром эллипса.
        int diameter = 2*CornerRadius;
        shape.AddRoundedRectangle(ClientRectangle,new Size(diameter,diameter));
        Region = new Region(shape);
    }

    int FrameHit(Point p)
    {
        if (!ClientRectangle.Contains(p) || Region?.IsVisible(p) == false) return 0;
        bool left=p.X<Grip, right=p.X>=ClientSize.Width-Grip;
        bool top=p.Y<Grip, bottom=p.Y>=ClientSize.Height-Grip;
        // После скругления самый угол недоступен для мыши. Расширяем зону захвата вдоль обоих краёв.
        if (top || bottom || left || right)
        {
            int reach = CornerRadius + Grip;
            if (p.X < reach && p.Y < reach) return 13;
            if (p.X >= ClientSize.Width-reach && p.Y < reach) return 14;
            if (p.X < reach && p.Y >= ClientSize.Height-reach) return 16;
            if (p.X >= ClientSize.Width-reach && p.Y >= ClientSize.Height-reach) return 17;
            return top ? 12 : bottom ? 15 : left ? 10 : 11;
        }
        if (minimize.Bounds.Contains(p) || close.Bounds.Contains(p)) return 1;
        return p.Y < TitleHeight ? HtCaption : 1;
    }

    protected override void WndProc(ref Message m)
    {
        const int WmNcHitTest=0x84, WmNcLeftDoubleClick=0xA3, WmSysCommand=0x112, ScMaximize=0xF030;
        if (m.Msg == WmNcHitTest && frameReady && WindowState == FormWindowState.Normal)
        {
            var pt = PointToClient(new Point(unchecked((int)m.LParam)));
            m.Result = (IntPtr)FrameHit(pt);
            return;
        }
        if ((m.Msg == WmNcLeftDoubleClick && m.WParam == (IntPtr)HtCaption) ||
            (m.Msg == WmSysCommand && ((long)m.WParam & 0xFFF0) == ScMaximize))
        {
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
    }

    sealed class CaptionButton : Button
    {
        readonly bool isClose;
        bool hover;
        internal CaptionButton(bool isClose)
        {
            this.isClose = isClose;
            AccessibleName = isClose ? "Закрыть" : "Свернуть";
            AccessibleRole = AccessibleRole.PushButton;
            BackColor = BarColor;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            DoubleBuffered = true;
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale=DeviceDpi / 96f;
            if (hover || (Focused && ShowFocusCues))
            {
                using var bg = new SolidBrush(isClose ? Color.FromArgb(197,57,74) : Color.FromArgb(44,55,66));
                g.FillRoundedRectangle(bg,new RectangleF(0,0,Width,Height),new SizeF(7*scale,7*scale));
            }
            using var pen = new Pen(hover ? Color.White : Color.FromArgb(191,203,216),1.5f*scale);
            float x=Width/2f, y=Height/2f, r=5*scale;
            if (isClose)
            {
                g.DrawLine(pen,x-r,y-r,x+r,y+r);
                g.DrawLine(pen,x-r,y+r,x+r,y-r);
            }
            else g.DrawLine(pen,x-r-scale,y,x+r+scale,y);
        }
    }
}
