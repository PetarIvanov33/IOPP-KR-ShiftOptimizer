using System.Drawing.Drawing2D;
namespace ShiftOptimizer.WinForms;

public sealed class HoursChart : Control
{
    private List<(string Name,int Hours)> data = [];
    private int maximum = 40;
    private int Pad => Math.Max(12, Font.Height / 2);
    private int TitleHeight => Math.Max(30, (int)Math.Ceiling(Font.Height * 1.65));
    private int AxisHeight => Font.Height + Pad;
    private int PlotTop => Pad + TitleHeight + AxisHeight + Pad;
    private int RowHeight => Math.Max(33, Font.Height + Pad);

    public HoursChart()
    {
        DoubleBuffered = true; BackColor = Color.White; ResizeRedraw = true;
        FontChanged += (_,_) => ResizeChart();
        DpiChangedAfterParent += (_,_) => ResizeChart();
    }
    public void SetData(List<(string Name,int Hours)> items,int cap)
    {
        data = items; maximum = cap; ResizeChart();
    }
    private void ResizeChart()
    {
        Height = Math.Max(170, PlotTop + data.Count * RowHeight + Pad);
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using var titleFont = new Font(Font.FontFamily, Font.Size * 1.45f, FontStyle.Bold);
        using var bar = new SolidBrush(Color.FromArgb(0,105,125));
        using var grid = new Pen(Color.FromArgb(220,229,234));
        var ink = Color.FromArgb(25,45,65);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g,"Работни часове по служител",titleFont,new Rectangle(Pad,Pad,Math.Max(1,Width-2*Pad),TitleHeight),ink,flags);
        if (data.Count == 0)
        {
            TextRenderer.DrawText(g,"Няма генериран график.",Font,new Point(Pad,Pad+TitleHeight+Pad),ink);
            return;
        }
        int scale = Math.Max(8,Math.Max(maximum,data.Max(v=>v.Hours)));
        int nameWidth = data.Max(v=>TextRenderer.MeasureText(v.Name,Font).Width);
        int left = Math.Min(Math.Max(70,Width/3),nameWidth+3*Pad);
        int right = TextRenderer.MeasureText(scale+" ч.",Font).Width + 2*Pad;
        int w = Math.Max(1,Width-left-right);
        int tickY = Pad + TitleHeight + Pad/2;
        int bottom = PlotTop + data.Count*RowHeight;
        for (int tick=0; tick<=scale; tick+=8)
        {
            int x = left+(int)Math.Round(w*tick/(double)scale);
            g.DrawLine(grid,x,PlotTop,x,bottom);
            string text = tick+" ч.";
            int tw = TextRenderer.MeasureText(text,Font).Width;
            TextRenderer.DrawText(g,text,Font,new Rectangle(x-tw/2,tickY,tw,AxisHeight),ink,flags);
        }
        for (int i=0;i<data.Count;i++)
        {
            int y = PlotTop+i*RowHeight; var item = data[i];
            TextRenderer.DrawText(g,item.Name,Font,new Rectangle(Pad,y,Math.Max(1,left-2*Pad),RowHeight),ink,flags);
            int barHeight = Math.Max(12,RowHeight-Pad);
            float bw = w*item.Hours/(float)scale;
            if (bw>0) g.FillRectangle(bar,left,y+(RowHeight-barHeight)/2,bw,barHeight);
            int valueX = left+(int)Math.Ceiling(bw)+Pad/2;
            TextRenderer.DrawText(g,item.Hours+" ч.",Font,new Rectangle(valueX,y,Math.Max(1,Width-valueX),RowHeight),ink,flags);
        }
    }
}
