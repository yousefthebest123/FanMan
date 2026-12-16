using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace FanMan;

public partial class MainWindow
{
    readonly List<(TextBox Temp,TextBox Percent)> columns=new();
    int picked;
    bool fixedMode,editing;

    void SetupEditor()
    {
        FixedSlider.ValueChanged+=(_,_)=>{
            if(editing)return;
            FixedNumber.Text=((int)FixedSlider.Value).ToString();
        };
        FixedNumber.TextChanged+=(_,_)=>{
            if(editing)return;
            if(int.TryParse(FixedNumber.Text,out int v)&&v is >=35 and <=100)
            {
                editing=true;FixedSlider.Value=v;editing=false;
            }
            DrawCurve();
        };
        Curve.SizeChanged+=(_,_)=>DrawCurve();
        Curve.MouseLeftButtonDown+=(_,e)=>{
            var pt=e.GetPosition(Curve);
            if(!TryRead(out var p))return;
            int temp=TempAt(pt.X);
            if(e.ClickCount==2){Insert(p,temp);return;}
            picked=Enumerable.Range(0,columns.Count).MinBy(i=>Math.Abs(X(p.Knots()[i])-pt.X));
            Highlight();DrawCurve();
            if(picked==columns.Count-1||Math.Abs(X(p.Knots()[picked])-pt.X)>14)return;
            drag=picked;Curve.CaptureMouse();
        };
        Curve.MouseMove+=(_,e)=>{
            if(drag<0||drag>=columns.Count-1||!TryRead(out var p))return;
            var pt=e.GetPosition(Curve);
            var t=p.Knots();
            var temp=Math.Clamp(TempAt(pt.X),drag==0?20:t[drag-1]+1,t[drag+1]-1);
            var speed=Math.Clamp(100-(int)Math.Round((pt.Y-12)*100/(Curve.ActualHeight-40)),
                drag==0?35:p.Points[drag-1],p.Points[drag+1]);
            editing=true;
            columns[drag].Temp.Text=temp.ToString();
            columns[drag].Percent.Text=speed.ToString();
            editing=false;
            DrawCurve();
        };
        Curve.MouseLeftButtonUp+=(_,_)=>{drag=-1;Curve.ReleaseMouseCapture();DrawCurve();};
        Curve.LostMouseCapture+=(_,_)=>drag=-1;
        SetPoints(balanced);
    }

    void CurveMode(object s,RoutedEventArgs e)=>Mode(false);
    void FixedMode(object s,RoutedEventArgs e)=>Mode(true);
    void Quick(object s,RoutedEventArgs e)=>FixedNumber.Text=((Button)s).Content.ToString()!.TrimEnd('%');
    void Mode(bool manual)
    {
        fixedMode=manual;
        FixedBox.Visibility=manual?Visibility.Visible:Visibility.Collapsed;
        CurveBox.Visibility=manual?Visibility.Collapsed:Visibility.Visible;
        CurveTab.Background=manual?Brushes.Transparent:Mint;
        FixedTab.Background=manual?Mint:Brushes.Transparent;
        CurveTab.Foreground=manual?Brushes.White:Brushes.Black;
        FixedTab.Foreground=manual?Brushes.Black:Brushes.White;
        DrawCurve();
    }

    void SetPoints(int[] speeds,int[]? temperatures=null,int? fixedSpeed=null,int index=0)
    {
        editing=true;drag=-1;
        Points.Children.Clear();columns.Clear();
        picked=Math.Clamp(index,0,speeds.Length-2);
        for(int i=0;i<speeds.Length;i++)
        {
            int key=i;
            var panel=new StackPanel();
            TextBox Field(int value,string unit)
            {
                var box=new TextBox{Text=value.ToString(),TextAlignment=TextAlignment.Center,
                    ToolTip="Point "+(key+1)+"  "+unit,MaxLength=3,IsReadOnly=key==speeds.Length-1,
                    Margin=new Thickness(2),Height=30,Padding=new Thickness(1),FontSize=14};
                box.GotKeyboardFocus+=(_,_)=>{picked=key;box.SelectAll();Highlight();DrawCurve();};
                box.TextChanged+=(_,_)=>{if(!editing)DrawCurve();};
                panel.Children.Add(box);
                return box;
            }
            columns.Add((Field(temperatures?[i]??30+i*10,"°C"),Field(speeds[i],"%")));
            Points.Children.Add(panel);
        }
        FixedSlider.Value=fixedSpeed??65;
        FixedNumber.Text=((int)FixedSlider.Value).ToString();
        editing=false;
        Highlight();Mode(fixedSpeed.HasValue);
    }

    void Highlight()
    {
        for(int i=0;i<columns.Count;i++)
        {
            var b=i==picked?Mint:Brushes.SlateGray;
            columns[i].Temp.BorderBrush=columns[i].Percent.BorderBrush=b;
        }
        Plus.IsEnabled=columns.Count<12;
        Minus.IsEnabled=columns.Count>2&&picked<columns.Count-1;
    }

    Policy EditorPolicy()
    {
        if(fixedMode)
        {
            if(!int.TryParse(FixedNumber.Text,out int v)||v is <35 or >100)
                throw new Exception("Enter a whole percentage from 35 to 100.");
            return new Policy("max",balanced,0,FixedPercent:v);
        }
        int[] Read(bool temp)=>columns.Select(pair=>int.TryParse((temp?pair.Temp:pair.Percent).Text,out int v)
            ?v:throw new Exception("Enter whole numbers for all temperatures and percentages.")).ToArray();
        var p=new Policy("max",Read(false),0,Temperatures:Read(true));
        p.Validate();return p;
    }

    bool TryRead(out Policy p)
    {
        try{p=EditorPolicy();return true;}
        catch(Exception ex){p=null!;EditorNote.Foreground=Amber;EditorNote.Text=ex.Message;return false;}
    }

    void AddKnot(object s,RoutedEventArgs e)
    {
        if(!TryRead(out var p))return;
        var t=p.Knots();
        var gap=t.Prepend(19).Zip(t,(a,b)=>(a,b)).MaxBy(g=>g.b-g.a);
        Insert(p,(gap.a+gap.b)/2);
    }
    void Insert(Policy p,int temp)
    {
        var t=p.Knots().ToList();
        if(t.Count>=12||t.Contains(temp)||temp<20||temp>=80)
        {EditorNote.Text="Choose an unused temperature from 20 to 79°C. Maximum 12 points.";return;}
        int at=t.FindIndex(x=>x>temp);
        var speeds=p.Points.ToList();
        t.Insert(at,temp);speeds.Insert(at,(int)Math.Round(p.Request(temp)));
        SetPoints(speeds.ToArray(),t.ToArray(),index:at);
    }
    void RemoveKnot(object s,RoutedEventArgs e)
    {
        if(columns.Count<=2||picked>=columns.Count-1)return;
        var rest=columns.Where((_,i)=>i!=picked).ToArray();
        if(rest.Any(c=>!int.TryParse(c.Temp.Text,out _)||!int.TryParse(c.Percent.Text,out _)))
        {EditorNote.Text="Fix incomplete values first.";return;}
        SetPoints(rest.Select(c=>int.Parse(c.Percent.Text)).ToArray(),rest.Select(c=>int.Parse(c.Temp.Text)).ToArray(),index:picked);
    }

    double X(double temp)=>42+(temp-20)*(Curve.ActualWidth-62)/60;
    double Y(double speed)=>12+(100-speed)*(Curve.ActualHeight-40)/100;
    int TempAt(double x)=>Math.Clamp(20+(int)Math.Round((x-42)*60/Math.Max(1,Curve.ActualWidth-62)),20,80);
    int Floor()=>frame?.Floors?.GetValueOrDefault(Selected(Channel),35)??35;
    void ShowTarget(Reading? r)
    {
        if(r==null||frame==null){PolicyInfo.Text="No control channels detected.";return;}
        var min=Floor();
        string active=r.Writable?"Monitoring":"Read only";
        if(frame.Targets.TryGetValue(r.Id,out int speed))
        {
            string kind=frame.Probe is {Seconds:>0} probe && probe.Channel==r.Id?"Test":
                profiles.TryGetValue(r.Id,out var p)&&p.FixedPercent is int v?$"Fixed {v}%":"Curve";
            active=$"{kind}   •   Target {speed}%";
            if(frame.Limits?.TryGetValue(r.Id,out var reason)==true)active+="   •   "+reason;
        }
        PolicyInfo.Text=active+"   •   Reported "+Format(r.Value,"%")+(r.Writable?$"   •   Minimum {min}%":"");
    }

    void DrawCurve()
    {
        if(editing||columns.Count==0)return;
        Curve.Children.Clear();
        if(!TryRead(out var p))return;
        EditorNote.Foreground=Brushes.LightSteelBlue;
        if(fixedMode)
        {
            EditorNote.Text=$"Draft {p.FixedPercent}%   •   Minimum {Floor()}%. Thermal protection can raise the target to 100% at 80°C. Apply to start.";
            return;
        }
        EditorNote.Text=drag>=0?$"Point {drag+1}   •   {p.Knots()[drag]}°C   •   {p.Points[drag]}%":
            "Drag a point or edit °C and % below. Double-click to add. Amber shows where safety limits raise the target.";
        if(page!=3||Curve.ActualWidth<80||Curve.ActualHeight<50)return;
        void Caption(string text,double x,double y)
        {
            var label=new TextBlock{Text=text,FontSize=11,Foreground=Brushes.LightSteelBlue};
            Canvas.SetLeft(label,x);Canvas.SetTop(label,y);Curve.Children.Add(label);
        }
        for(int v=0;v<=100;v+=25)
        {
            Line(Curve,X(20),Y(v),X(80),Y(v),Brushes.DarkSlateGray);
            Caption(v+"%",1,Y(v)-8);
        }
        for(int t=20;t<=80;t+=10)Caption(t+"°C",X(t)-13,Y(0)+8);
        var path=new Polyline{Stroke=Mint,StrokeThickness=2.5};
        path.Points.Add(new Point(X(20),Y(p.Points[0])));
        for(int i=0;i<columns.Count;i++)path.Points.Add(new Point(X(p.Knots()[i]),Y(p.Points[i])));
        Curve.Children.Add(path);
        double Effective(int t)=>Math.Max(Floor(),Math.Max(p.Request(t),2*t-60));
        for(int t=20;t<80;t++)
            if(Effective(t)>p.Request(t)||Effective(t+1)>p.Request(t+1))
                Line(Curve,X(t),Y(Effective(t)),X(t+1),Y(Effective(t+1)),Amber,2);
        for(int i=0;i<columns.Count;i++)
        {
            double d=i==picked?16:11;
            var dot=new Ellipse{Width=d,Height=d,Fill=i==picked?Brushes.White:Mint,Stroke=Mint,StrokeThickness=2,
                ToolTip=$"{p.Knots()[i]}°C  /  {p.Points[i]}%"};
            Canvas.SetLeft(dot,X(p.Knots()[i])-d/2);Canvas.SetTop(dot,Y(p.Points[i])-d/2);
            Curve.Children.Add(dot);
        }
    }
}
