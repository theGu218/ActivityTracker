using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;

namespace ActivityTracker;

// 各页共用的矢量图表画布，由外层窗口按可用宽度缩放。
internal partial class Board : Canvas
{
    private const int W = 920;
    private readonly int design;
    private readonly bool night;
    private readonly Overview model;
    private readonly Action<string> edit;
    private readonly Action<DateOnly> select;
    private readonly Action toggleBrief;
    private readonly bool expanded;
    private readonly Row[] listed;

    public Board(Overview report, bool dark, Action<string> editApp, Action<DateOnly> selectDay,
        bool briefExpanded, Action toggleBrief)
    {
        Width = W;
        model = report;
        this.toggleBrief = toggleBrief;
        expanded = briefExpanded;
        listed = expanded ? [.. model.SummaryRows, .. model.Brief] : model.SummaryRows;
        night = dark;
        design = report.Data.Display.Layout;
        edit = editApp;
        select = selectDay;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        if (design == 1) DrawAnalytics();
        else DrawClock();
    }

    Look look => Look.For(model.Data.Display.Style, night);
    string Paper => look.Card;
    string Layer => look.Card;
    string Wash => look.Bg;
    string Rule => look.Line;
    string Soft => look.Track;
    string Text => look.Ink;
    string Hint => look.Muted;
    string Accent => look.Accents[model.Data.Display.Hue];
    string Blue => look.Blue;
    string Purple => look.Purple;
    const string BaseFont = "Segoe UI, Microsoft YaHei UI";
    string Digit => look.Digits;
    const string CN = "Microsoft YaHei UI, Segoe UI";
    const string Symbols = "Segoe Fluent Icons, Segoe MDL2 Assets";
    static SolidColorBrush Ink(string code)
    {
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(code));
        b.Freeze();return b;
    }
    T Add<T>(T e,double x,double y) where T: FrameworkElement
    {
        SetLeft(e,x);SetTop(e,y);Children.Add(e);return e;
    }
    TextBlock T(string s,double x,double y,double size=14,string? color=null,int weight=400,string font=BaseFont,int align=0)
    {
        var e = new TextBlock{Text=s,FontFamily=new FontFamily(font),FontSize=size,
            FontWeight=FontWeight.FromOpenTypeWeight(weight),Foreground=Ink(color??Text),
            TextWrapping=TextWrapping.NoWrap};
        e.Measure(new Size(5000,500));
        return Add(e,x-e.DesiredSize.Width*align/2,y-e.DesiredSize.Height/2);
    }
    void Mid(string s,double x,double y,double n=14,string? c=null,int bold=400,string font=BaseFont)=>T(s,x,y,n,c,bold,font,1);
    void Right(string s,double x,double y,double n=14,string? c=null,int bold=400,string font=BaseFont)=>T(s,x,y,n,c,bold,font,2);
    void I(string glyph,double x,double y,double n=16,string? color=null)=>Mid(glyph,x,y,n,color??Hint,400,Symbols);
    Rectangle Box(double x,double y,double w,double h,string c,double radius=0,string? stroke=null)
        =>Add(new Rectangle{Width=w,Height=h,RadiusX=radius,RadiusY=radius,Fill=Ink(c),
              Stroke=stroke==null?null:Ink(stroke),StrokeThickness=stroke==null?0:1},x,y);
    Ellipse Dot(double cx,double cy,double radius,string c)=>Add(new Ellipse{Width=radius*2,Height=radius*2,Fill=Ink(c)},cx-radius,cy-radius);
    void Line(double x,double y,double a,double b,string? c=null,double w=1,bool dash=false)
    {
        var l=Add(new Line{X1=x,Y1=y,X2=a,Y2=b,Stroke=Ink(c??Rule),StrokeThickness=w,SnapsToDevicePixels=true},0,0);
        if(dash) l.StrokeDashArray=new DoubleCollection([3,4]);
    }
    static Point Pt(double x,double y,double r,double deg)
    {
        double a=(deg-90)*Math.PI/180;
        return new Point(x+r*Math.Cos(a),y+r*Math.Sin(a));
    }
    ShapePath Arc(double x,double y,double r,double start,double end,string color,double thickness,bool round=true)
    {
        PathFigure f=new(){StartPoint=Pt(x,y,r,start)};
        f.Segments.Add(new ArcSegment(Pt(x,y,r,end),new Size(r,r),0,end-start>180,SweepDirection.Clockwise,true));
        var cap=round?PenLineCap.Round:PenLineCap.Flat;
        return Add(new ShapePath{Data=new PathGeometry([f]),Stroke=Ink(color),StrokeThickness=thickness,
            StrokeStartLineCap=cap,StrokeEndLineCap=cap},0,0);
    }
    static void Tip(FrameworkElement e,string s)
    {
        e.ToolTip=s;ToolTipService.SetInitialShowDelay(e,140);ToolTipService.SetShowDuration(e,15000);
    }
    private void Hit(double x,double y,double width,double height,string help,Action click)
    {
        var area = Box(x,y,width,height,"#00000000",6);
        area.Cursor = Cursors.Hand;
        area.MouseLeftButtonUp += (_,e) => { e.Handled = true; click(); };
        area.MouseEnter += (_,_) => area.Fill = Ink(look.Hover);
        area.MouseLeave += (_,_) => area.Fill = Brushes.Transparent;
        Tip(area,help);
        System.Windows.Automation.AutomationProperties.SetName(area,help);
    }

    private void AppName(Row row, double x, double y, double maxWidth)
    {
        var name = T(row.App,x,y,14,Text,500);
        name.Width = maxWidth;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        if (row.Key.Length == 0)
        {
            I(expanded ? "\uE70E" : "\uE70D", x-24, y);
            Hit(x-40,y-16,maxWidth+40,32,"展开或收起其他短时使用",toggleBrief);
            return;
        }
        Logo(row.Key,x-24,y);
        Hit(x-40,y-16,maxWidth+40,32,row.App+"  ·  "+row.Category+"  ·  编辑名称和分类",()=>edit(row.Key));
    }

    private string ColorFor(int i) => look.Category(i, model.Data.Display.Hue);

    private string ColorFor(Row row) => row.Audio switch
    {
        true => Blue, false => Purple,
        _ => ColorFor(Array.FindIndex(model.Categories,c=>c.Name==row.Category))
    };

    private void Logo(string key, double cx, double cy, double size=25)
    {
        int index = AppArt.Index(key);
        if (index < 0)
        {
            Box(cx-12,cy-12,24,24,Soft,6);
            var first = System.Globalization.StringInfo.GetNextTextElement(key);
            Mid(first.ToUpperInvariant(),cx,cy,13,Accent,600);
            return;
        }
        Add(AppArt.Create(index,size),cx-size/2,cy-size/2);
    }
}
