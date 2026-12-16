using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Input;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Win32;
using Tray=System.Windows.Forms.NotifyIcon;
using FilePath=System.IO.Path;

namespace FanMan;
public record Choice(string Id,string Label);

public partial class MainWindow : Window
{
    static readonly Brush Mint=new SolidColorBrush(Color.FromRgb(85,235,205)), Blue=Brushes.DeepSkyBlue, Amber=Brushes.Orange;
    readonly string[] names={"Overview","Fans","Heat","Curves","Activity","Settings","Fan Lab","Profiles"};
    readonly string[] icons={"\uE80F","\uE9D9","\uE9CA","\uE9D2","\uE9D5","\uE713","\uE9F9","\uE8B7"};
    readonly DispatcherTimer timer=new();
    readonly TextBox[] fields=new TextBox[6];
    // Keep one schema per sensor layout. Samples retain numbers only.
    sealed class Layout(Reading[] data)
    {
        public readonly Reading[] Fields=data;
        public readonly Dictionary<string,int> Index=data.Select((x,i)=>(x.Id,i)).ToDictionary(x=>x.Id,x=>x.i);
        public bool Matches(Reading[] next)
        {
            if(next.Length!=Fields.Length)return false;
            for(int i=0;i<next.Length;i++)if(next[i].Id!=Fields[i].Id)return false;
            return true;
        }
    }
    Layout? layout;
    readonly List<(DateTime At,Layout Schema,double[] Values)> history=new(1801);
    readonly Dictionary<string,double> peaks=new();
    readonly Dictionary<string,Policy> profiles=new();
    readonly Dictionary<Panel,Dictionary<string,(TextBlock Value,TextBlock Note)>> tiles=new();
    readonly Queue<string> log=new();
    readonly Dictionary<Panel,Dictionary<string,Polyline>> traces=new();
    readonly Session session;
    readonly bool demo,test;
    readonly Tray tray=new();
    readonly string prefs=FilePath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FanMan","updates.enabled");
    Frame? frame;
    bool busy,closing,closed,started;
    int page,drag=-1;
    string lastIssue="";
    long holdUntil;
    string? restart;
    static readonly int[] balanced={40,45,55,68,82,100};

    public MainWindow(bool demo,bool test)
    {
        this.demo=demo; this.test=test;session=new(demo);
        InitializeComponent();
        try{settings=test?new():Preferences.Read(ConfigPath);}
        catch{settings=new();Log("Saved settings could not be loaded.");}
        Fault.Visibility=demo?Visibility.Visible:Visibility.Collapsed;
        ListScenes();BuildStage();
        Interval.SelectedIndex=Math.Clamp(settings.Refresh,0,2);
        FanSearch.TextChanged+=(_,_)=>{if(page==1)Render();};
        HeatSelect.SelectionChanged+=(_,_)=>{AlertValue.Text=settings.Alerts.GetValueOrDefault(Selected(HeatSelect),80).ToString();};
        LabPlot.SizeChanged+=(_,_)=>RenderLab();
        LabSpan.SelectionChanged+=(_,_)=>Dispatcher.InvokeAsync(RenderLab);
        LeftFan.SelectionChanged+=(_,_)=>Dispatcher.InvokeAsync(RenderLab);
        RightFan.SelectionChanged+=(_,_)=>Dispatcher.InvokeAsync(RenderLab);
        ProbeChannel.SelectionChanged+=(_,_)=>Dispatcher.InvokeAsync(RenderLab);
        Title="FanMan"+(demo?"  •  Simulator":"");
        if(demo)Switch.Content="Return to live mode";
        Admin.Visibility=demo||Cooling.Elevated?Visibility.Collapsed:Visibility.Visible;
        AutoCheck.IsChecked=!test&&File.Exists(prefs);
        foreach(int i in new[]{0,1,2,3,6,7,4,5})
        {
            int index=i;
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(new TextBlock{Text=icons[i],FontFamily=new FontFamily("Segoe MDL2 Assets"),Margin=new Thickness(0,0,13,0)});
            row.Children.Add(new TextBlock{Text=names[i]});
            var b=new Button{Tag=i,Content=row,HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(13,10,12,10)};
            b.Click+=(_,_)=>Navigate(index);Nav.Children.Add(b);
        }
        for(int i=0;i<6;i++)
        {
            var p=new StackPanel{Margin=new Thickness(4)};
            p.Children.Add(new TextBlock{Text=(30+i*10)+"°C",HorizontalAlignment=HorizontalAlignment.Center});
            var box=fields[i]=new TextBox{Text=balanced[i].ToString(),IsReadOnly=i==5,TextAlignment=TextAlignment.Center};
            p.Children.Add(box);Points.Children.Add(p);
        }
        foreach(var field in fields)field.TextChanged+=(_,_)=>DrawCurve();
        Curve.MouseLeftButtonDown+=(_,e)=>{
            drag=Math.Clamp((int)Math.Round(e.GetPosition(Curve).X*6/Math.Max(1,Curve.ActualWidth)-.5),0,5);
            Curve.CaptureMouse();MovePoint(e);
        };
        Curve.MouseMove+=(_,e)=>{if(drag>=0)MovePoint(e);};
        Curve.MouseLeftButtonUp+=(_,_)=>{drag=-1;Curve.ReleaseMouseCapture();};
        Curve.LostMouseCapture+=(_,_)=>drag=-1;
        Channel.SelectionChanged+=(_,_)=>Choose();
        HeatSelect.SelectionChanged+=(_,_)=>DrawGraphs();
        SizeChanged+=(_,_)=>Dispatcher.InvokeAsync(()=>{DrawGraphs();DrawCurve();},DispatcherPriority.Background);
        timer.Tick+=async (_,_)=>await Poll(new("poll"));
        Interval.SelectionChanged+=(_,_)=>{
            settings.Refresh=Interval.SelectedIndex;
            timer.Interval=TimeSpan.FromSeconds(frame?.Probe is {Seconds:>0}?1:Interval.SelectedIndex+1);
            Persist();
        };
        timer.Interval=TimeSpan.FromSeconds(Interval.SelectedIndex+1);
        Loaded+=Boot;
        Closing+=CloseWindow;
        PreviewKeyDown+=async (_,e)=>{
            if(Keyboard.Modifiers!=ModifierKeys.Control)return;
            if(e.Key==Key.R){e.Handled=true;await Poll(new("all"));}
            if(e.Key==Key.M){e.Handled=true;OpenMini(this,new RoutedEventArgs());}
            if(e.Key==Key.F){e.Handled=true;Navigate(1);FanSearch.Focus();FanSearch.SelectAll();}
        };
        Navigate(0);
    }

    async void Boot(object sender,RoutedEventArgs e)
    {
        try
        {
            tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
            tray.Text="FanMan";
            var menu=new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Open FanMan",null,(_,_)=>{Show();WindowState=WindowState.Normal;Activate();tray.Visible=false;Render();});
            menu.Items.Add("Mini view",null,(_,_)=>OpenMini(this,new RoutedEventArgs()));
            menu.Items.Add("Restore all fans",null,async (_,_)=>await Poll(new("all")));
            menu.Items.Add("Exit",null,(_,_)=>Close());
            tray.ContextMenuStrip=menu;
            tray.DoubleClick+=(_,_)=>{Show();WindowState=WindowState.Normal;Activate();tray.Visible=false;Render();};
            session.Start();started=true;
            Log(demo?"Simulator started":"Monitoring started");
            await Poll(new("poll"));
            if(test)
            {
                Tests.Assert(frame?.Data.Length>10);
                Tests.Assert(Icon!=null && Nav.Children.Count==8 && history.Count==1);
                if(Environment.GetEnvironmentVariable("FANMAN_PREVIEW")=="1")
                {
                    history.Clear();
                    using var source=new Cooling(true);
                    var now=DateTime.Now;
                    for(int i=180;i>=1;i--)
                    {
                        var sample=source.Step(new(i==36?"mismatch":"poll"));
                        history.Add((now.AddSeconds(-i),new Layout(sample.Data),sample.Data.Select(x=>x.Value??double.NaN).ToArray()));
                    }
                }
                for(int i=0;i<names.Length;i++){Navigate(i);UpdateLayout();Render();Preview(names[i]);}
                Navigate(3);
                Channel.SelectedValue="fan0";
                Source.SelectedValue="cpu";
                Tach.SelectedValue="fan0/rpm";
                Tests.Assert(Draft().Source=="cpu" && Draft().Rpm=="fan0/rpm");
                Second.SelectedValue="gpu";
                Tests.Assert(Draft().Second=="gpu");
                Replay(this,new RoutedEventArgs());
                StageOne(this,new RoutedEventArgs());
                Tests.Assert(staged.Count==1);
                SaveScene(this,new RoutedEventArgs());
                Tests.Assert(settings.Scenes.Count==1);
                await ApplyGroup();
                Tests.Assert(frame!.Targets.Count==1);
                await Poll(new("all"));
                OpenMini(this,new RoutedEventArgs());
                Tests.Assert(mini!=null && summary!.Text.Contains("RPM"));
                mini!.Close();
                Navigate(6);
                await Poll(new("probe","fan0"));
                Tests.Assert(frame.Probe?.Seconds>0);
                await Poll(new("all"));
                await Poll(new("apply","fan0",Draft()));
                Tests.Assert(frame!.Targets.ContainsKey("fan0"));
                await Poll(new("all"));
                Tests.Assert(frame!.Targets.Count==0);
                Close();return;
            }
            if(!closing)timer.Start();
            if(AutoCheck.IsChecked==true)await CheckUpdate();
        }
        catch(Exception ex){if(test){Console.Error.WriteLine(ex);Application.Current.Shutdown(1);return;}Warn(ex.Message);}
    }
    void Navigate(int n)
    {
        page=n;PageTitle.Text=names[n];
        for(int i=0;i<names.Length;i++)
        {
            Pages.Children[i].Visibility=i==n?Visibility.Visible:Visibility.Collapsed;
            var b=Nav.Children.OfType<Button>().Single(x=>(int)x.Tag==i);
            b.Background=i==n?new SolidColorBrush(Color.FromRgb(27,61,70)):Brushes.Transparent;
            b.Foreground=i==n?Mint:Brushes.LightSteelBlue;
        }
        if(n==7)BuildStage();
        if(Pages.Parent is ScrollViewer viewer)viewer.ScrollToTop();
        Render();
        Dispatcher.InvokeAsync(()=>{DrawCurve();DrawGraphs();},DispatcherPriority.Loaded);
    }
    void LogOnce(string text){if(!log.Any(x=>x.EndsWith(text)))Log(text);}
    void Log(string text)
    {
        log.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"   "+text);
        while(log.Count>150)log.Dequeue();
        Events.Text=string.Join(Environment.NewLine,log.Reverse());
    }
    void Warn(string text)
    {
        if(text=="" && Environment.TickCount64<holdUntil)return;
        if(text!="")holdUntil=Environment.TickCount64+7500;
        Warning.Text=text;Banner.Visibility=text==""?Visibility.Collapsed:Visibility.Visible;
        if(lastIssue!=text && text!="")
        {
            Log(text);
            if(tray.Visible)tray.ShowBalloonTip(4000,"FanMan",text,System.Windows.Forms.ToolTipIcon.Warning);
        }
        lastIssue=text;
    }
    async Task Poll(Command cmd)
    {
        if(closing||!started)return;
        if(busy)
        {
            if(cmd.Action=="poll")return;
            while(busy&&!closing)await Task.Delay(50);
            if(closing)return;
        }
        busy=true;
        try
        {
            var old=frame;
            frame=await session.Send(cmd);
            var now=DateTime.Now;
            var interval=TimeSpan.FromSeconds(frame.Probe is {Seconds:>0}?1:Interval.SelectedIndex+1);
            if(timer.Interval!=interval)timer.Interval=interval;
            if(cmd.Action=="poll")
            {
                if(layout==null||!layout.Matches(frame.Data))layout=new Layout(frame.Data);
                history.Add((now,layout,frame.Data.Select(x=>x.Value??double.NaN).ToArray()));
                if(history.Count>1800)history.RemoveAt(0);
            }
            foreach(var r in frame.Data)if(r.Value is double v)peaks[r.Id]=Math.Max(v,peaks.GetValueOrDefault(r.Id,v));
            if(cmd.Action=="apply" && frame.Accepted)profiles[cmd.Id]=cmd.Rule!;
            if(cmd.Group!=null)
            {
                if(frame.Accepted)foreach(var (id,p) in cmd.Group)profiles[id]=p;
                SceneNote.Text=frame.Accepted?"Applied "+cmd.Group.Count+" curves. Check actual RPM on Fans.":"Selection failed. Review Activity.";
            }
            if(cmd.Action=="poll" && frame.Data.Length==0)LogOnce("No sensors found. Review hardware access in Settings.");
            if(old?.Probe is {Seconds:>0} && frame.Probe is {Seconds:0} finished)
                Log("Identification "+(finished.Interrupted?"stopped":"finished")+" • "+Label(finished.Channel));
            if(cmd.Action!="poll")Log(cmd.Action+" "+cmd.Id+" • "+frame.Targets.Count+" active");
            if(old!=null && old.Targets.Count>frame.Targets.Count && cmd.Action=="poll" && old.Probe is not {Seconds:>0})Log("Active control count decreased. Check channel status.");
            Warn(string.Join(Environment.NewLine,frame.Issues.Concat(alarms.Check(frame.Data,settings.Alerts))));
            RefreshMini();
            Access.Text=demo?"●  SIMULATION":frame.Admin?"●  Administrator":"●  Read only";
            Status.Text=$"{frame.Data.Length} sensors    /    {frame.Targets.Count} active controls    /    {now:HH:mm:ss}"+(!frame.Admin&&!demo?"    /    Run as admin to enable control":"");
            if(IsVisible&&WindowState!=WindowState.Minimized)Render();
        }
        catch(Exception ex)
        {
            timer.Stop();if(summary!=null)summary.Text="Disconnected. Check cooling.";Warn("Connection lost. Verify fan speeds. "+ex.Message);
            Status.Text="Disconnected • readings are stale";ApplyButton.IsEnabled=false;
            if(test)throw;
        }
        finally{busy=false;}
    }
    async void CloseWindow(object? sender,CancelEventArgs e)
    {
        if(closed)return;
        e.Cancel=true;
        if(closing)return;
        closing=true;timer.Stop();IsEnabled=false;
        try
        {
            while(busy)await Task.Delay(50);
            if(started)
            {
                var result=await session.Send(new("all"));
                if(result.Issues.Any(x=>x.StartsWith("Reset pending")))
                {
                    restart=null;
                    MessageBox.Show("A fan reset is still pending. Verify cooling and restart the PC if necessary.","FanMan");
                }
                await session.Close();
            }
        }
        catch(Exception ex)
        {
            restart=null;
            if(test){Console.Error.WriteLine(ex);Application.Current.Shutdown(1);return;}
            MessageBox.Show("Unable to confirm shutdown. Check cooling. "+ex.Message,"FanMan");
        }
        mini?.Close();tray.ContextMenuStrip?.Dispose();tray.Dispose();closed=true;
        if(restart!=null)
        {
            try{Process.Start(new ProcessStartInfo(Environment.ProcessPath!,restart=="admin"?"":restart){UseShellExecute=true,Verb=restart=="admin"?"runas":"open"});}
            catch(Exception ex){MessageBox.Show(ex.Message,"FanMan");}
        }
        _ = Dispatcher.InvokeAsync(Close);
    }
    void Restart(string args){restart=args;Close();}
    void Elevate(object s,RoutedEventArgs e)=>Restart("admin");
    void SwitchMode(object s,RoutedEventArgs e)=>Restart(demo?"":"--demo");
    void Rescan(object s,RoutedEventArgs e)=>Restart(demo?"--demo":"");
    void ToTray(object s,RoutedEventArgs e){tray.Visible=true;Hide();tray.ShowBalloonTip(2000,"FanMan","Double-click the fan icon to reopen.",System.Windows.Forms.ToolTipIcon.Info);}
    async void Restore(object s,RoutedEventArgs e)=>await Poll(new("all"));
    async void ResetOne(object s,RoutedEventArgs e)=>await Poll(new("reset",Selected(Channel)));
    void ClearPeaks(object s,RoutedEventArgs e){peaks.Clear();Render();}
    static string Selected(ComboBox box)=>box.SelectedValue as string??"";
    static string Format(double? v,string unit)=>v is double n?n.ToString("N0")+(unit=="load"?"%":" "+unit):"N/A";
    static void Options(ComboBox box,IEnumerable<Choice> options)
    {
        var choices=options.ToArray();
        if(box.ItemsSource is Choice[] old && old.SequenceEqual(choices))return;
        var current=Selected(box);
        box.ItemsSource=choices;
        if(choices.Any(x=>x.Id==current))box.SelectedValue=current;
        else if(choices.Length>0)box.SelectedIndex=0;
    }
    void Cards(Panel panel,IEnumerable<Reading> items,bool interactive=false)
    {
        var data=items.ToArray();
        if(!tiles.TryGetValue(panel,out var map)||!map.Keys.SequenceEqual(data.Select(x=>x.Id)))
        {
            panel.Children.Clear();tiles[panel]=map=new();traces[panel]=new();
            if(data.Length==0)panel.Children.Add(new TextBlock{Text="No readings available. Check Settings for hardware access.",Margin=new Thickness(6,10,6,20)});
            foreach(var r in data)
            {
                var stack=new StackPanel();
                var card=new Border{Style=(Style)FindResource("Panel"),Child=stack,ToolTip=r.Device+" • "+r.Id};
                var value=new TextBlock{FontSize=24,FontWeight=FontWeights.SemiBold};
                var note=new TextBlock{Style=(Style)FindResource("Muted"),TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap};
                stack.Children.Add(new TextBlock{Text=TitleOf(r),TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis});
                var ribbon=new DockPanel();
                var trace=new Polyline{Width=52,Height=28,VerticalAlignment=VerticalAlignment.Center,
                    Stroke=Mint,StrokeThickness=1.8,StrokeLineJoin=PenLineJoin.Round,Margin=new Thickness(3,0,0,0)};
                traces[panel][r.Id]=trace;
                DockPanel.SetDock(trace,Dock.Right);ribbon.Children.Add(trace);ribbon.Children.Add(value);
                stack.Children.Add(ribbon);stack.Children.Add(note);
                if(interactive)
                {
                    card.Cursor=Cursors.Hand;card.MouseLeftButtonUp+=(_,_)=>{Navigate(3);Channel.SelectedValue=r.Id;};
                }
                if(!interactive && r.Unit=="RPM" && panel!=LabStats)
                {
                    card.Cursor=Cursors.Hand;
                    card.MouseLeftButtonUp+=(_,_)=>{
                        if(frozen!=null)ToggleFreeze(this,new RoutedEventArgs());
                        Navigate(6);LeftFan.SelectedValue=r.Id;
                        if(Selected(RightFan)==r.Id && RightFan.Items.Count>1)RightFan.SelectedIndex=LeftFan.SelectedIndex==0?1:0;
                    };
                }
                panel.Children.Add(card);map[r.Id]=(value,note);
            }
        }
        foreach(var r in data)
        {
            var (v,n)=map[r.Id];
            v.Text=Format(r.Value,r.Unit);
            var trace=traces[panel][r.Id];
            v.Foreground=(r.Unit=="°C" && r.Value>=80)||(panel==LabStats && r.Id=="gap" && r.Value>=800)
                ?Amber:r.Id=="b"||r.Id=="m2"?Blue:Mint;
            trace.Stroke=v.Foreground;
            string traceId=r.Id;
            if(panel==Metrics)
            {
                traceId=r.Id switch{
                    "m1"=>frame!.Data.FirstOrDefault(x=>x.Id=="cpu"||x.Name.Contains("CPU Package"))?.Id??"",
                    "m2"=>frame!.Data.FirstOrDefault(x=>x.Id=="gpu"||x.Id.StartsWith("nv/")&&x.Unit=="°C"||x.Name.StartsWith("GPU Core"))?.Id??"",
                    _=>""
                };
            }
            if(panel==LabStats || traceId=="" || (panel.ActualWidth>0&&panel.ActualWidth<710))trace.Visibility=Visibility.Collapsed;
            else
            {
                var recent=history.TakeLast(48).Select(x=>ValueAt(x.Schema,x.Values,traceId)).Where(x=>x!=null).Select(x=>x!.Value).ToArray();
                trace.Visibility=recent.Length<2?Visibility.Collapsed:Visibility.Visible;
                if(recent.Length>=2)
                {
                    double hi=recent.Max(),lo=recent.Min(),mid=(hi+lo)/2;
                    double range=Math.Max(hi-lo,r.Unit=="RPM"?300:8);
                    var points=new PointCollection();
                    for(int i=0;i<recent.Length;i++)points.Add(new Point(i*50.0/(recent.Length-1)+1,14-(recent[i]-mid)/range*24));
                    trace.Points=points;
                }
            }
            n.Text=interactive?(frame!.Targets.TryGetValue(r.Id,out var speed)?"Target "+speed+"%":r.Writable?"Tune channel  ›":"Read only")+"  •  "+r.Device:
                r.Unit=="°C" && peaks.TryGetValue(r.Id,out var peak)?"Peak "+Format(peak,r.Unit)+"  •  "+r.Device:r.Device;
        }
    }
    void Render()
    {
        if(frame==null)return;
        var rows=frame.Data;
        var heat=rows.Where(r=>r.Unit=="°C").ToArray();
        var fans=rows.Where(r=>r.Unit=="RPM").ToArray();
        var controls=rows.Where(r=>r.Unit=="%").ToArray();
        Choice Item(Reading r)=>new(r.Id,r.Device+"  /  "+TitleOf(r));
        bool Match(Reading r)=>(r.Name+" "+TitleOf(r)+" "+r.Device+" "+r.Id).Contains(FanSearch.Text.Trim(),StringComparison.OrdinalIgnoreCase);
        switch(page)
        {
            case 0:
                var cpu=heat.Where(x=>x.Id=="cpu"||x.Id.Contains("cpu/")||x.Name.Contains("CPU Package")).Max(x=>x.Value);
                var gpu=heat.Where(x=>x.Id=="gpu"||x.Id.StartsWith("nv/")||x.Name.StartsWith("GPU Core")).Max(x=>x.Value);
                FleetTitle.Text=demo?"SIMULATION    /    NO HARDWARE ACCESS":frame.Targets.Count>0?"CUSTOM COOLING":"MONITORING";
                FleetNote.Text=$"{fans.Length} RPM sensors    •    {controls.Count(x=>x.Writable)} writable    •    {frame.Targets.Count} active";
                Cards(Metrics,[new("m1","Hottest CPU sensor","CPU", "°C",cpu),new("m2","Hottest GPU core","GPU","°C",gpu),
                    new("m3","RPM channels","Fans reporting","",fans.Count(x=>x.Value>0))]);
                Cards(Overview,fans);break;
            case 1:Cards(Controls,controls.Where(Match),true);Cards(Fans,fans.Where(Match));break;
            case 6:RenderLab();break;
            case 2:Options(HeatSelect,heat.Select(Item));Cards(Heat,heat);
                AlertInfo.Text=(settings.Alerts.TryGetValue(Selected(HeatSelect),out var limit)?"Alert at "+limit+"°C":"No alert set")+"    •    "+settings.Alerts.Count+" configured. Clears 3°C below the limit.";
                break;
            case 3:
                Options(Source,new[]{new Choice("max","Hottest available sensor")}.Concat(heat.Select(Item)));
                Options(Second,new[]{new Choice("","None")}.Concat(heat.Select(Item)));
                Options(Tach,new[]{new Choice("","Unpaired")}.Concat(fans.Select(Item)));
                Options(Channel,controls.Select(Item));
                var selected=controls.FirstOrDefault(x=>x.Id==Selected(Channel));
                ApplyButton.IsEnabled=selected?.Writable==true;
                PolicyInfo.Text=selected==null?"No control channels detected.":!selected.Writable?"Read only. Check permissions or hardware support.":
                    frame.Targets.TryGetValue(selected.Id,out var speed)?"Active target "+speed+"%  •  "+selected.Id:"No curve applied  •  "+selected.Id;
                break;
            case 4:Cards(Power,rows.Where(r=>r.Unit=="W"||r.Unit=="load"));break;
        }
        DrawGraphs();
    }
    void Choose()
    {
        string id=Selected(Channel);
        Alias.Text=settings.Aliases.GetValueOrDefault(id,"");
        ReplayPlot.Children.Clear();
        ReplayInfo.Text="Replay the draft on recent temperature readings. This does not write to hardware.";
        if(profiles.TryGetValue(id,out var policy))Fill(policy);
        else
        {
            Source.SelectedIndex=0;Second.SelectedIndex=0;Band.Text="2";
            Tach.SelectedValue=frame?.Data.Any(x=>x.Id==id+"/rpm"&&x.Value!=null)==true?id+"/rpm":"";
            Delay.Text="4";SetPoints(balanced);
        }
        if(frame!=null)Dispatcher.InvokeAsync(Render);
    }
    void SetPoints(int[] points){for(int i=0;i<6;i++)fields[i].Text=points[i].ToString();}
    void Preset(object s,RoutedEventArgs e)=>SetPoints(((Button)s).Content.ToString() switch{
        "Quiet"=>[35,35,45,60,80,100],"Performance"=>[50,60,70,82,94,100],"Full speed"=>[100,100,100,100,100,100],_=>balanced});
    void Fill(Policy p)
    {
        p.Validate();SetPoints(p.Points);Delay.Text=p.Delay.ToString();
        Source.SelectedValue=p.Source;Tach.SelectedValue=p.Rpm;Second.SelectedValue=p.Second;Band.Text=p.Band.ToString();
        if(Source.SelectedIndex<0 || Tach.SelectedIndex<0 || Second.SelectedIndex<0)Warn("Check sensor choices. This curve refers to missing sensors.");
    }
    Policy Draft()
    {
        if(Source.SelectedIndex<0||Second.SelectedIndex<0||Tach.SelectedIndex<0)throw new Exception("Review the temperature and RPM choices.");
        var p=new Policy(Selected(Source),fields.Select(x=>int.Parse(x.Text)).ToArray(),int.Parse(Delay.Text),Selected(Tach),Selected(Second),int.Parse(Band.Text));
        p.Validate();return p;
    }
    async void Apply(object s,RoutedEventArgs e)
    {
        try
        {
            var id=Selected(Channel);
            var p=Draft();
            if(!demo && MessageBox.Show($"Enable manual control for {Channel.Text}?\nSources: {Source.Text} / {Second.Text}\nSpeeds: {string.Join(", ",p.Points)}%\n\nClose competing controllers. Confirm this is a fan, never a pump. Verify actual RPM and temperatures after applying.",
                "FanMan",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await Poll(new("apply",id,p));
        }catch(Exception ex){MessageBox.Show(ex.Message,"Check curve");}
    }
    void Save(object s,RoutedEventArgs e)
    {
        try{var p=Draft();var d=new SaveFileDialog{Filter="Curve profile|*.json",FileName="FanMan.json"};if(d.ShowDialog()==true)File.WriteAllText(d.FileName,JsonSerializer.Serialize(p));}
        catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    void LoadProfile(object s,RoutedEventArgs e)
    {
        try{var d=new OpenFileDialog{Filter="Curve profile|*.json"};if(d.ShowDialog()!=true)return;
            if(new FileInfo(d.FileName).Length>16384)throw new Exception("Profile too large.");
            Fill(JsonSerializer.Deserialize<Policy>(File.ReadAllText(d.FileName))??throw new Exception("Invalid profile"));}
        catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    static void Line(Canvas c,double x,double y,double end,double bottom,Brush color,double width=1)
    {
        c.Children.Add(new System.Windows.Shapes.Line{X1=x,Y1=y,X2=end,Y2=bottom,Stroke=color,StrokeThickness=width});
    }
    static void GridLines(Canvas c)
    {
        c.Children.Clear();
        for(int i=0;i<=4;i++)
        {
            var y=10+(c.ActualHeight-20)*i/4;
            Line(c,0,y,c.ActualWidth,y,new SolidColorBrush(Color.FromRgb(43,61,82)));
            var text=new TextBlock{Text=(100-25*i).ToString(),FontSize=11,Foreground=Brushes.LightSlateGray};
            Canvas.SetTop(text,y-8);c.Children.Add(text);
        }
    }
    void DrawGraphs()
    {
        if(frame==null||(page!=0&&page!=2))return;
        Canvas c=page==0?History:HeatPlot;
        if(c.ActualWidth<60)return;
        GridLines(c);
        var temps=frame.Data.Where(x=>x.Unit=="°C").ToArray();
        var ids=page==2?new[]{Selected(HeatSelect)}:new[]{
            temps.FirstOrDefault(x=>x.Name.Contains("CPU Package",StringComparison.OrdinalIgnoreCase)||x.Id=="cpu")?.Id??temps.FirstOrDefault(x=>x.Id.Contains("cpu/"))?.Id,
            temps.FirstOrDefault(x=>x.Id.StartsWith("nv/")||x.Id=="gpu"||x.Name.StartsWith("GPU Core"))?.Id};
        if(page==0)Legend.Text="Mint   CPU     /     Blue   GPU core     •     °C";
        var now=DateTime.Now;
        for(int i=0;i<ids.Length;i++)
        {
            if(ids[i]==null)continue;
            var series=new Polyline{Stroke=i==0?Mint:Blue,StrokeThickness=2.5};
            foreach(var (at,schema,values) in history.TakeLast(185))
            {
                double age=(now-at).TotalSeconds;
                if(age>180)continue;
                if(!schema.Index.TryGetValue(ids[i]!,out int index))continue;
                var v=values[index];
                if(!double.IsFinite(v))continue;
                series.Points.Add(new Point(30+(1-age/180)*(c.ActualWidth-32),10+(1-Math.Clamp(v,0,100)/100)*(c.ActualHeight-20)));
            }
            c.Children.Add(series);
        }
    }
    void DrawCurve()
    {
        if(page!=3||Curve.ActualWidth<50||Curve.ActualHeight<25)return;
        GridLines(Curve);
        var line=new Polyline{Stroke=Mint,StrokeThickness=3};
        Curve.Children.Add(line);
        for(int i=0;i<6;i++)
        {
            int.TryParse(fields[i].Text,out var v);
            double x=(i+.5)*Curve.ActualWidth/6,y=10+(100-Math.Clamp(v,0,100))*(Curve.ActualHeight-20)/100;
            line.Points.Add(new Point(x,y));
            var dot=new Ellipse{Width=14,Height=14,Fill=Mint,Stroke=Brushes.White};
            Canvas.SetLeft(dot,x-7);Canvas.SetTop(dot,y-7);Curve.Children.Add(dot);
        }
    }
    void MovePoint(MouseEventArgs e)
    {
        if(drag<0||drag>=5)return;
        int lo=35,hi=100;
        if(drag>0&&int.TryParse(fields[drag-1].Text,out var a))lo=Math.Clamp(a,35,100);
        if(int.TryParse(fields[drag+1].Text,out var b))hi=Math.Clamp(b,lo,100);
        fields[drag].Text=Math.Clamp((int)Math.Round(100-100*(e.GetPosition(Curve).Y-10)/(Curve.ActualHeight-20)),lo,hi).ToString();
    }
    async void Export(object s,RoutedEventArgs e)
    {
        try
        {
            var d=new SaveFileDialog{Filter="CSV|*.csv",FileName=demo?"FanMan-demo.csv":"FanMan.csv"};
            if(d.ShowDialog()!=true)return;
            string Q(string v)=>"\""+("=+-@".Contains(v.FirstOrDefault())?"'":"")+v.Replace("\"","\"\"")+"\"";
            var samples=history.ToArray();
            var path=d.FileName;
            await Task.Run(()=>{
            using var file=new StreamWriter(path,false,new System.Text.UTF8Encoding(true));
            file.WriteLine("time,device,id,sensor,value,unit");
            foreach(var (at,schema,values) in samples)
            for(int i=0;i<values.Length;i++)
            {
                var r=schema.Fields[i];
                string value=double.IsFinite(values[i])?values[i].ToString(CultureInfo.InvariantCulture):"";
                file.WriteLine($"{at:O},{Q(r.Device)},{Q(r.Id)},{Q(r.Name)},{value},{Q(r.Unit)}");
            }
            });
            Log("Export complete");
        }catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    void CopyReport(object s,RoutedEventArgs e)
    {
        if(frame==null)return;
        try{Clipboard.SetText(Title+" "+Program.Version+"\n"+string.Join("\n",frame.Data.Select(r=>r.Id+" "+r.Device+" "+r.Name+" "+Format(r.Value,r.Unit)))+"\n"+Events.Text);Log("Diagnostics copied");}
        catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    async Task CheckUpdate()
    {
        UpdateInfo.Text="Checking GitHub...";
        try{UpdateInfo.Text=await Program.Check();Log(UpdateInfo.Text);if(UpdateInfo.Text.StartsWith("Update available"))PageTitle.Text=names[page]+"   •   "+UpdateInfo.Text;}
        catch(Exception ex){UpdateInfo.Text="Could not check for updates. "+ex.Message;}
    }
    async void Update(object s,RoutedEventArgs e)=>await CheckUpdate();
    void Preference(object s,RoutedEventArgs e)
    {
        try{Directory.CreateDirectory(FilePath.GetDirectoryName(prefs)!);if(AutoCheck.IsChecked==true)File.WriteAllText(prefs,"yes");else File.Delete(prefs);}
        catch(Exception ex){MessageBox.Show(ex.Message);}
    }
    void OpenUrl(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch(Exception ex){MessageBox.Show(ex.Message);}}
    void OpenReleases(object s,RoutedEventArgs e)=>OpenUrl(Program.Releases+"/latest");
    void Pawn(object s,RoutedEventArgs e)=>OpenUrl("https://pawnio.eu/");
}
