using System.Drawing.Drawing2D;

namespace Zapret;

internal sealed class UpdateSplash : Form
{
    readonly string component;
    readonly Icon? logo;
    internal int Percent { get; private set; }
    string stage = "Проверяем релиз…";
    int Px(int units) => (int)Math.Round(units * DeviceDpi / 96d);
    internal UpdateSplash(Form main, bool app, bool xray=false)
    {
        component = xray ? "Xray-core" : app ? "Zapret UI" : "компонентов Flowseal";
        Text = "Обновление " + component;
        Icon = main.Icon;
        ShowInTaskbar = main.ShowInTaskbar;
        Opacity = main.Opacity;
        DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.Manual;
        Location = main.Location;
        _ = Handle;
#if NET6_0
        logo = main.Icon == null ? null : new Icon(main.Icon,Px(48),Px(48));
#else
        logo = System.Drawing.Icon.ExtractIcon(Application.ExecutablePath,0,Px(48));
#endif
        Disposed += (_,_) => logo?.Dispose();
        ClientSize = new Size(Px(392),Px(240));
        var area = Screen.FromControl(main).WorkingArea;
        Location = new Point(
            Math.Clamp(main.Left+(main.Width-Width)/2,area.Left,Math.Max(area.Left,area.Right-Width)),
            Math.Clamp(main.Top+(main.Height-Height)/2,area.Top,Math.Max(area.Top,area.Bottom-Height)));
        using var shape = new GraphicsPath();
        shape.AddRoundedRectangle(ClientRectangle,new Size(Px(17),Px(17)));
        Region = new Region(shape);
        FormClosing += (_, e) => { if(e.CloseReason==CloseReason.UserClosing) e.Cancel=true; };
    }

    internal void UpdatePercent(int n)
    {
        if (IsDisposed) return;
        Percent=Math.Clamp(n,0,100);
        SetStage(Percent==100 ? "Проверяем файлы…" : "Загрузка…");
    }
    internal void SetStage(string text)
    {
        if (IsDisposed) return;
        stage=text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using var background=new LinearGradientBrush(ClientRectangle,Color.FromArgb(29,53,53),
            Color.FromArgb(21,27,36),LinearGradientMode.Vertical);
        g.FillRectangle(background,ClientRectangle);
        using var edge=new Pen(Color.FromArgb(54,85,81));
        g.DrawRoundedRectangle(edge,new Rectangle(0,0,Width-1,Height-1),new Size(Px(17),Px(17)));
        if (logo!=null) g.DrawIcon(logo,new Rectangle((Width-Px(48))/2,Px(28),Px(48),Px(48)));
        var mint=Color.FromArgb(100,237,196);
        var muted=Color.FromArgb(183,200,212);
        int inset=Px(30), span=Width-inset*2;
        void Label(string text,int top,int size,Color color,TextFormatFlags alignment,bool bold=false,int trim=0)
        {
            using var font=new Font("Segoe UI",Px(size),bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
            TextRenderer.DrawText(g,text,font,new Rectangle(inset,Px(top),span-Px(trim),Px(size+10)),color,
                TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|alignment);
        }
        Label("Zapret UI",82,23,Color.White,TextFormatFlags.HorizontalCenter,true);
        Label(Text,118,14,muted,TextFormatFlags.HorizontalCenter);
        Label(stage,161,13,muted,TextFormatFlags.Left,trim:50);
        Label(Percent+"%",161,14,mint,TextFormatFlags.Right,true);
        var track=new RectangleF(inset,Px(194),span,Px(8));
        using var baseColor=new SolidBrush(Color.FromArgb(49,67,73));
        using var fill=new LinearGradientBrush(track,Color.FromArgb(40,189,154),mint,0f);
        var radius=new SizeF(Px(4),Px(4));
        g.FillRoundedRectangle(baseColor,track,radius);
        if(Percent>0) {
            var filled=new RectangleF(track.X,track.Y,span*Percent/100f,track.Height);
            float corner=Math.Min(filled.Width/2,radius.Width);
            g.FillRoundedRectangle(fill,filled,new SizeF(corner,corner));
        }
    }
}

internal sealed partial class MainWindow
{
    UpdateSplash StartSplash(bool app, bool xray=false)
    {
        var splash = new UpdateSplash(this,app,xray);
        try
        {
            Hide();
            splash.Show();
            splash.Update();
            return splash;
        }
        catch { splash.Dispose(); Show(); throw; }
    }

    void FinishSplash(UpdateSplash splash)
    {
        splash.Dispose();
        // При успешном обновлении приложения главное окно уже закрыто. В остальных случаях возвращаем его.
        if (!IsDisposed && !Disposing) { Show(); Activate(); }
    }
}
