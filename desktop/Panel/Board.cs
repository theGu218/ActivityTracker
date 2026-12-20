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
    private readonly int zoom;
    private readonly long? center;

    public Board(Overview report, bool dark, Action<string> editApp, Action<DateOnly> selectDay,
                 int level = 0, long? centerTime = null)
    {
        Width = W;
        model = report;
        night = dark;
        design = report.Data.Display.Layout;
        edit = editApp;
        select = selectDay;
        zoom = level;
        center = centerTime;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        if (design == 1) DrawAnalytics();
        else if (design == 2) DrawClock();
        else DrawTimeline();
    }

    string Paper => night ? "#151C28" : "#FFFFFF";
    string Layer => night ? "#1E2736" : "#FFFFFF";
    string Wash => night ? "#101722" : "#F3F6FA";
    string Rule => night ? "#303B4C" : "#E5EAF0";
    string Soft => night ? "#273345" : "#F0F3F7";
    string Text => night ? "#EFF4FA" : "#182637";
    string Hint => night ? "#A5B2C6" : "#607086";
    string Accent => design switch { 0=>night?"#59D6C2":"#027E70",1=>night?"#A6A5FF":"#5656CE",_=>night?"#73DCC8":"#137F74" };
    string Second => design switch { 0 => night?"#8BAFFA":"#4E79DC",1=>night?"#50CABB":"#14A299",_=>night?"#F3B86F":"#D08229"};
    string Blue => night ? "#85B7FF" : "#3975CC";
    string Purple => night ? "#C59AF8" : "#8853C7";
    const string BaseFont = "Segoe UI, Microsoft YaHei UI";
    const string Digit = "Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI";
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
        area.MouseEnter += (_,_) => area.Fill = Ink("#10008080");
        area.MouseLeave += (_,_) => area.Fill = Brushes.Transparent;
        Tip(area,help);
        System.Windows.Automation.AutomationProperties.SetName(area,help);
    }

    private void AppName(Row row, double x, double y, double maxWidth)
    {
        var name = T(row.App,x,y,14,Text,500);
        name.Width = maxWidth;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        Logo(row.Key,x-24,y);
        Hit(x-40,y-16,maxWidth+40,32,row.App+"  ·  "+row.Category+"  ·  编辑名称和分类",()=>edit(row.Key));
    }

    private string ColorFor(int i) => (i % 6) switch
    {
        0 => Accent, 1 => Second, 2 => Purple, 3 => night?"#F4B561":"#BA7812",
        4 => night?"#F493AE":"#BA446E", _ => night?"#78C1EE":"#2172A5"
    };

    private string ColorFor(Row row) => row.Audio switch
    {
        true => Blue, false => Purple,
        _ => ColorFor(Array.FindIndex(model.Categories,c=>c.Name==row.Category))
    };

    private void Logo(string key, double cx, double cy, double size=25)
    {
        int index = key switch { "code.exe"=>0, "msedge.exe"=>1, "cloudmusic.exe"=>2, "mumu"=>3, _=>-1 };
        if (index < 0)
        {
            Box(cx-12,cy-12,24,24,Soft,6);
            var first = System.Globalization.StringInfo.GetNextTextElement(key);
            Mid(first.ToUpperInvariant(),cx,cy,13,Accent,600);
            return;
        }
        var c=Add(new Canvas{Width=32,Height=32,RenderTransform=new ScaleTransform(size/32,size/32)},cx-size/2,cy-size/2);
        void Draw(string path,string color)=>c.Children.Add(new ShapePath{Data=Geometry.Parse(path),Fill=Ink(color)});
        switch(index){
            case 0:
                Draw("M 2,9 L 6,6 23,20 23,28 Z","#1476BC");
                Draw("M 2,23 L 6,26 27,9 22,2 Z","#008AE4");
                Draw("M 22,2 L 30,5 30,27 22,30 Z","#23ACF5");
                Draw("M 6,6 L 2,9 2,23 6,26 6,21 4,20 4,12 6,11 Z","#1376B8");
                break;
            case 1:
                Draw("M 1,16 C 1,-3 29,-5 31,14 C 31,20 24,21 21,17 C 24,10 9,8 8,19 L 2,21Z","#12B3CB");
                Draw("M 1,16 C 3,5 19,3 22,15 C 19,11 12,12 12,17 C 12,26 26,25 30,21 C 21,39 -1,31 1,16 Z","#147BD7");
                Draw("M 12,16 C 10,23 22,26 30,21 C 27,30 12,34 8,23 C 7,20 8,17 12,16 Z","#1553A5");
                Draw("M 2,10 C 7,-2 27,-2 30,11 C 27,6 23,7 20,10 C 15,5 8,5 2,10Z","#15C68F");break;
            case 2:
                c.Children.Add(new Ellipse{Width=32,Height=32,Fill=Ink("#ED3B45")});
                Draw("M 19,4 Q 14,5 14,10 L 14,14 C 7,17 12,24 17,20 Q 19,18 17,15 C 23,15 24,23 16,24 C 5,24 5,11 12,10 L 12,8 C 2,9 1,26 16,27 C 29,26 28,11 17,12 Q 15,7 20,7Z M 15,16 Q 17,19 14,19 Q 12,18 15,16 Z","#FFFFFF");break;
            case 3:
                c.Children.Add(new Rectangle{Width=32,Height=32,RadiusX=8,RadiusY=8,Fill=Ink("#376DFA")});
                Draw("M 5,23 L 5,9 Q 6,6 9,9 L 16,16 23,9 Q 26,6 27,9 L 27,23 23,23 23,15 16,22 9,15 9,23Z","#FFFFFF");
                Draw("M 11,8 L 16,13 21,8Z","#68EDE0");break;
        }
    }
}
