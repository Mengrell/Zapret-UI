#if NET6_0
using System.Drawing.Drawing2D;

namespace Zapret;

// В .NET 6 нет встроенных методов рисования скруглённых прямоугольников.
internal static class Windows7
{
    internal static void AddRoundedRectangle(this GraphicsPath path, RectangleF rect, SizeF size)
    {
        float w = Math.Min(size.Width, rect.Width), h = Math.Min(size.Height, rect.Height);
        if (w <= 0 || h <= 0) { path.AddRectangle(rect); return; }
        path.AddArc(rect.Left, rect.Top, w, h, 180, 90);
        path.AddArc(rect.Right-w, rect.Top, w, h, 270, 90);
        path.AddArc(rect.Right-w, rect.Bottom-h, w, h, 0, 90);
        path.AddArc(rect.Left, rect.Bottom-h, w, h, 90, 90);
        path.CloseFigure();
    }

    internal static void FillRoundedRectangle(this Graphics g, Brush brush, RectangleF rect, SizeF size)
    {
        using var shape = new GraphicsPath();
        shape.AddRoundedRectangle(rect, size);
        g.FillPath(brush, shape);
    }

    internal static void DrawRoundedRectangle(this Graphics g, Pen pen, RectangleF rect, SizeF size)
    {
        using var shape = new GraphicsPath();
        shape.AddRoundedRectangle(rect, size);
        g.DrawPath(pen, shape);
    }
}
#endif
