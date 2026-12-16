using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Globalization;
using Microsoft.Win32;

namespace FanMan;
public partial class MainWindow
{
    readonly Preferences settings;
    readonly ThermalAlarms alarms=new();
    readonly Dictionary<string,Assignment> staged=new();
    string ConfigPath=>System.IO.Path.Combine(System.IO.Path.GetDirectoryName(prefs)!,demo?"simulation.json":"desktop.json");
    void Persist()
    {
        if(test)return;
        try{settings.Save(ConfigPath);}
        catch(Exception e){Warn("Cannot save settings. "+e.Message);}
    }
    string TitleOf(Reading r)=>settings.Aliases.TryGetValue(r.Id,out var alias)?alias:r.Name;
    string Label(string id)
    {
        if(id=="max")return "Hottest available";
        var row=frame?.Data.FirstOrDefault(x=>x.Id==id);
        return row==null?"Missing ("+id+")":row.Device+" / "+TitleOf(row);
    }
    void Rename(object sender,RoutedEventArgs e)
    {
        var id=Selected(Channel);
        if(id=="")return;
        var name=Alias.Text.Trim();
        if(name=="")settings.Aliases.Remove(id);else settings.Aliases[id]=name;
        Persist();tiles.Clear();Log("Channel name updated • "+Label(id));Render();
    }
    void ClearFilter(object s,RoutedEventArgs e)=>FanSearch.Clear();
    void GoCurves(object s,RoutedEventArgs e)=>Navigate(3);
    void GoProfiles(object s,RoutedEventArgs e)=>Navigate(7);
    void GoLab(object s,RoutedEventArgs e)=>Navigate(6);
    void SetAlert(object s,RoutedEventArgs e)
    {
        string id=Selected(HeatSelect);
        if(id.Length==0)return;
        if(!int.TryParse(AlertValue.Text,out var limit)||limit<20||limit>120)
        {Warn("Enter an alert between 20 and 120°C.");return;}
        settings.Alerts[id]=limit;Persist();Render();
    }
    void ClearAlert(object s,RoutedEventArgs e)
    {settings.Alerts.Remove(Selected(HeatSelect));Persist();Render();}
    void StageOne(object s,RoutedEventArgs e)
    {
        try
        {
            var r=frame!.Data.Single(x=>x.Id==Selected(Channel));
            staged[r.Id]=new(r.Device,r.Name,Draft());
            SceneNote.Text="Added "+TitleOf(r)+". Load another channel or save the selection.";
            Navigate(7);BuildStage();
        }catch(Exception ex){Warn(ex.Message);}
    }
    void StageMany(object s,RoutedEventArgs e)
    {
        if(frame==null)return;
        Policy rule;
        try{rule=Draft();}catch(Exception ex){Warn(ex.Message);return;}
        var choices=new Dictionary<Reading,CheckBox>();
        var root=new DockPanel{Margin=new Thickness(18)};
        var description=new TextBlock{Text="Stage a copy for each selected channel. Review RPM pairings before applying. Nothing is written yet.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,14)};
        DockPanel.SetDock(description,Dock.Top);root.Children.Add(description);
        var commit=new Button{Content="Stage selected",Style=(Style)FindResource("Primary")};
        DockPanel.SetDock(commit,Dock.Bottom);root.Children.Add(commit);
        var list=new StackPanel();
        foreach(var r in frame.Data.Where(x=>x.Writable && x.Unit=="%"))
        {
            var box=new CheckBox{Content=Label(r.Id)+"  ("+r.Id+")",Foreground=Brushes.White,Margin=new Thickness(2,8,0,8),IsChecked=r.Id==Selected(Channel)};
            list.Children.Add(box);choices[r]=box;
        }
        if(choices.Count==0){Warn("No writable fans. Check permissions.");return;}
        root.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var win=new Window{Owner=this,Title="Copy curve",Width=510,Height=450,Background=Background,Foreground=Foreground,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=root};
        commit.Click+=(_,_)=>win.DialogResult=true;
        if(win.ShowDialog()!=true)return;
        foreach(var (r,box) in choices.Where(x=>x.Value.IsChecked==true))
        {
            string rpm=r.Id==Selected(Channel)?rule.Rpm:
                frame.Data.Any(x=>x.Id==r.Id+"/rpm" && x.Value!=null)?r.Id+"/rpm":"";
            staged[r.Id]=new(r.Device,r.Name,rule with {Rpm=rpm});
        }
        SceneNote.Text="Curves staged. Review your channels and pairings.";Navigate(7);
    }
    void BuildStage()
    {
        StagedRows.Children.Clear();
        ApplyScene.IsEnabled=staged.Count>0;
        if(staged.Count==0)StagedRows.Children.Add(new TextBlock{Text="Choose a channel in Curves, then click Stage for profile.",Margin=new Thickness(4,4,4,16)});
        foreach(var (id,item) in staged)
        {
            var line=new DockPanel{Margin=new Thickness(0,3,0,10)};
            var remove=new Button{Content="Remove"};
            remove.Click+=(_,_)=>{staged.Remove(id);BuildStage();};
            DockPanel.SetDock(remove,Dock.Right);line.Children.Add(remove);
            var edit=new Button{Content="Edit"};
            edit.Click+=(_,_)=>{
                Navigate(3);Channel.SelectedValue=id;
                if(Selected(Channel)==id)Fill(item.Rule);else Warn("This channel is missing.");
            };
            DockPanel.SetDock(edit,Dock.Right);line.Children.Add(edit);
            var stack=new StackPanel();
            var p=item.Rule;
            stack.Children.Add(new TextBlock{Text=Label(id),Foreground=Mint,FontWeight=FontWeights.SemiBold});
            stack.Children.Add(new TextBlock{Text=Label(p.Source)+(p.Second==""?"":" + "+Label(p.Second))+"   •   "+string.Join(" / ",p.Points)+"%"});
            stack.Children.Add(new TextBlock{Foreground=Brushes.LightSteelBlue,Text=$"{p.Delay}s delay   •   {p.Band}°C hysteresis   •   "+(p.Rpm==""?"Unpaired":Label(p.Rpm))});
            line.Children.Add(stack);StagedRows.Children.Add(line);
        }
    }
    void ListScenes()
    {
        SceneList.ItemsSource=settings.Scenes.ToArray();
        if(settings.Scenes.Count>0)SceneList.SelectedIndex=0;
    }
    void Recall(object s,RoutedEventArgs e)
    {
        if(SceneList.SelectedItem is not Scene item)return;
        staged.Clear();
        foreach(var kv in item.Channels)staged.Add(kv.Key,kv.Value);
        SceneName.Text=item.Name;SceneNote.Text="Loaded for review. No fan settings changed.";BuildStage();
    }
    void Forget(object s,RoutedEventArgs e)
    {
        if(SceneList.SelectedItem is not Scene item || MessageBox.Show("Delete "+item.Name+"?","FanMan",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        settings.Scenes.Remove(item);Persist();ListScenes();SceneNote.Text="Profile removed from disk.";
    }
    void SaveScene(object s,RoutedEventArgs e)
    {
        var name=SceneName.Text.Trim();
        if(name==""||staged.Count==0){SceneNote.Text="Enter a name and stage at least one channel.";return;}
        var old=settings.Scenes.FirstOrDefault(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));
        if(old!=null)
        {
            if(!test&&MessageBox.Show("Replace "+name+"?","FanMan",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            settings.Scenes.Remove(old);
        }
        settings.Scenes.Insert(0,new(name,new(staged)));ListScenes();SceneNote.Text="Saved "+name+".";Persist();
    }
    void Capture(object s,RoutedEventArgs e)
    {
        if(frame==null)return;
        if(frame.Probe is {Seconds:>0}){SceneNote.Text="Finish the identification test first.";return;}
        staged.Clear();
        foreach(var r in frame.Data)
            if(frame.Targets.ContainsKey(r.Id)&&profiles.TryGetValue(r.Id,out var p)&&frame.Probe is not {Seconds:>0})
                staged[r.Id]=new(r.Device,r.Name,p);
        BuildStage();SceneNote.Text="Captured "+staged.Count+" active curves.";
    }
    void ClearScene(object s,RoutedEventArgs e){staged.Clear();BuildStage();SceneNote.Text="Selection cleared.";}
    async void RunScene(object s,RoutedEventArgs e)=>await ApplyGroup();
    async Task ApplyGroup()
    {
        if(staged.Count==0||frame==null)return;
        foreach(var (id,item) in staged)
        {
            var r=frame.Data.FirstOrDefault(x=>x.Id==id);
            if(r==null||!r.Writable||r.Device!=item.Device||r.Name!=item.Name)
            {SceneNote.Text="Check hardware identity or write access for "+id+".";return;}
        }
        var group=staged.ToDictionary(x=>x.Key,x=>x.Value.Rule);
        if(!demo&&MessageBox.Show("Apply to these channels?\n\n"+string.Join("\n",staged.Keys.Select(id=>Label(id)+" ("+id+")"))+
            "\n\nVerify each physical header and RPM pairing. Do not include pumps. A failed write requests automatic control for the entire selection.",
            "Review profile",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        await Poll(new("group",Group:group));
    }

    static double? ValueAt(Layout schema,double[] values,string id)
    {
        if(schema.Index.TryGetValue(id,out int index)&&double.IsFinite(values[index]))return values[index];
        return null;
    }
    static double? High(Layout schema,double[] values)
    {
        double? high=null;
        for(int i=0;i<values.Length;i++)
            if(schema.Fields[i].Unit=="°C" && values[i] is >0 and <=130 && (high==null||values[i]>high))high=values[i];
        return high;
    }
    void Replay(object sender,RoutedEventArgs e)
    {
        ReplayPlot.Children.Clear();
        try
        {
            var p=Draft();
            var loop=new Loop(p);
            var points=new List<Sample>();
            int releases=0;
            foreach(var (time,schema,values) in history.TakeLast(600))
            {
                double? t=p.Source=="max"?High(schema,values):ValueAt(schema,values,p.Source);
                if(p.Second!="")
                {
                    var t2=ValueAt(schema,values,p.Second);
                    t=t2!=null&&t!=null?Math.Max(t.Value,t2.Value):null;
                }
                if(t==null||t<=0||t>=85)
                {
                    releases++;loop=new Loop(p);points.Add(new(time,t,null));continue;
                }
                loop.Speed=loop.Next(loop.Demand(t.Value),time.Ticks/TimeSpan.TicksPerMillisecond);
                points.Add(new(time,t,loop.Speed));
            }
            var good=points.Where(x=>x.B.HasValue).ToArray();
            if(good.Length==0){ReplayInfo.Text="No valid history for this draft. Check sensor choice or collect more samples.";return;}
            ReplayInfo.Text=$"Temperature (mint, °C) and draft (blue, %)   •   Mean {good.Average(x=>x.B):F0}%   •   Peak {good.Max(x=>x.B):F0}%   •   {releases} excluded samples\nEstimate only. Channel limits and extra hardware guards can raise the target or release control.";
            Plot(ReplayPlot,points,100);
        }catch(Exception ex){ReplayInfo.Text=ex.Message;}
    }

    record Sample(DateTime Time,double? A,double? B);
    List<Sample>? frozen;
    List<Sample> comparison=new();
    static void Plot(Canvas c,List<Sample> data,double limit)
    {
        c.Children.Clear();
        if(c.ActualWidth<80||data.Count==0)return;
        var h=c.ActualHeight-34;var w=c.ActualWidth-65;
        var start=data[0].Time;
        var seconds=Math.Max(1,(data[^1].Time-start).TotalSeconds);
        for(int i=0;i<=4;i++)
        {
            var y=10+i*h/4;
            Line(c,46,y,w+46,y,Brushes.DarkSlateGray,.7);
            var t=new TextBlock{Text=(limit*(4-i)/4).ToString("N0"),FontSize=11,Foreground=Brushes.LightSteelBlue};
            Canvas.SetTop(t,y-8);c.Children.Add(t);
            var at=new TextBlock{Text=start.AddSeconds(i*seconds/4).ToString("HH:mm:ss"),FontSize=10,Foreground=Brushes.LightSlateGray};
            Canvas.SetTop(at,h+15);Canvas.SetLeft(at,22+w*i/4);c.Children.Add(at);
        }
        for(int series=0;series<2;series++)
        {
            Brush brush=series==0?Mint:Blue;
            Polyline? line=null;Point? end=null;
            foreach(var v in data)
            {
                var n=series==0?v.A:v.B;
                if(n==null){line=null;end=null;continue;}
                if(line==null){line=new Polyline{Stroke=brush,StrokeThickness=2.5,StrokeLineJoin=PenLineJoin.Round};c.Children.Add(line);}
                end=new Point(46+w*(v.Time-start).TotalSeconds/seconds,10+h*(1-Math.Clamp(n.Value/limit,0,1)));
                line.Points.Add(end.Value);
            }
            if(end is Point pt)
            {
                var dot=new Ellipse{Width=8,Height=8,Fill=brush};
                Canvas.SetLeft(dot,pt.X-4);Canvas.SetTop(dot,pt.Y-4);c.Children.Add(dot);
            }
        }
    }
    void InspectPair(object sender,MouseEventArgs e)
    {
        if(comparison.Count==0 || LabPlot.ActualWidth<=65)return;
        double ratio=Math.Clamp((e.GetPosition(LabPlot).X-46)/(LabPlot.ActualWidth-65),0,1);
        var time=comparison[0].Time+(comparison[^1].Time-comparison[0].Time)*ratio;
        var p=comparison.MinBy(x=>Math.Abs((x.Time-time).Ticks))!;
        double? diff=p.A!=null&&p.B!=null?Math.Abs(p.A.Value-p.B.Value):null;
        CursorInfo.Text=$"{p.Time:HH:mm:ss}   A {Format(p.A,"RPM")}    B {Format(p.B,"RPM")}    Gap {Format(diff,"RPM")}";
    }
    void LeavePair(object sender,MouseEventArgs e)=>CursorInfo.Text="Hover over the chart to inspect readings.";
    void ToggleFreeze(object s,RoutedEventArgs e)
    {
        frozen=frozen==null?comparison:null;
        LeftFan.IsEnabled=RightFan.IsEnabled=LabSpan.IsEnabled=frozen==null;
        Freeze.Content=frozen==null?"Freeze graph":"Return to live";RenderLab();
    }
    void ExportPair(object s,RoutedEventArgs e)
    {
        var d=new SaveFileDialog{FileName="FanMan-RPM.csv",Filter="CSV|*.csv"};
        if(d.ShowDialog()!=true)return;
        try
        {
            using var f=new StreamWriter(d.FileName);
            f.WriteLine("time,fan_A_RPM,fan_B_RPM,absolute_gap_RPM");
            foreach(var r in comparison)
                f.WriteLine(FormattableString.Invariant($"{r.Time:O},{r.A:F0},{r.B:F0},{(r.A!=null&&r.B!=null?Math.Abs(r.A.Value-r.B.Value):default(double?)):F0}"));
            Log("Exported RPM comparison of "+LeftFan.Text+" and "+RightFan.Text);
        }catch(Exception ex){Warn(ex.Message);}
    }
    void RenderLab()
    {
        if(frame==null||page!=6)return;
        var options=frame.Data.Where(x=>x.Unit=="RPM").Select(x=>new Choice(x.Id,Label(x.Id))).ToArray();
        if(frozen==null)
        {
            bool first=RightFan.SelectedIndex<0;
            Options(LeftFan,options);Options(RightFan,options);
            if(first && options.Length>1)RightFan.SelectedIndex=1;
            var cutoff=DateTime.Now.AddSeconds(-new[]{60,180,600}[Math.Max(0,LabSpan.SelectedIndex)]);
            var a=Selected(LeftFan);var b=Selected(RightFan);
            comparison=history.Where(x=>x.At>=cutoff).Select(x=>new Sample(x.At,ValueAt(x.Schema,x.Values,a),a==b?null:ValueAt(x.Schema,x.Values,b))).ToList();
        }
        var last=comparison.LastOrDefault();
        var pairs=comparison.Where(x=>x.A!=null&&x.B!=null).Select(x=>Math.Abs(x.A!.Value-x.B!.Value)).ToArray();
        Cards(LabStats,[new("a",LeftFan.Text,"Fan A","RPM",last?.A),new("b",RightFan.Text,"Fan B","RPM",last?.B),
            new("gap","Absolute difference","Gap","RPM",last?.A!=null&&last.B!=null?Math.Abs(last.A.Value-last.B.Value):null)]);
        LabSummary.Text=pairs.Length==0?"Choose two distinct sensors with RPM readings.":$"{pairs.Length} paired samples   •   Mean gap {pairs.Average():N0} RPM   •   Peak gap {pairs.Max():N0} RPM   •   {pairs.Count(x=>x>=800)} samples at 800+ RPM";
        var top=comparison.Select(x=>Math.Max(x.A??0,x.B??0)).DefaultIfEmpty(0).Max();
        Plot(LabPlot,comparison,Math.Max(1000,Math.Ceiling(top/500)*500));
        Options(ProbeChannel,frame.Data.Where(x=>x.Unit=="%"&&x.Writable).Select(x=>new Choice(x.Id,Label(x.Id))));
        var report=frame.Probe;
        bool running=report is {Seconds:>0};
        ProbeButton.IsEnabled=!running&&ProbeChannel.SelectedIndex>=0&&!frame.Targets.ContainsKey(Selected(ProbeChannel));
        ProbeChannel.IsEnabled=!running;StopProbe.IsEnabled=running;
        UsePair.IsEnabled=report?.Candidate!=null;
        if(report==null){ProbeState.Text=ProbeButton.IsEnabled?"Ready":"Select an idle writable channel. Check administrator access.";return;}
        ProbeState.Text=Label(report.Channel)+"   •   "+(running?$"{report.Seconds}s remaining":report.Interrupted?"Stopped":report.Candidate==null?"No clear match. Verify manually.":"Likely match. Confirm physically before pairing.");
        if(previous==report)return;
        previous=report;
        Results.Children.Clear();
        foreach(var r in report.Results.Take(6))
        {
            var line=new DockPanel{Margin=new Thickness(0,4,0,3)};
            var value=new TextBlock{Text=$"{r.Before:N0} to {r.Peak:N0} RPM   (+{r.Rise:N0})",Foreground=report.Candidate==r.Id?Mint:Brushes.White};
            DockPanel.SetDock(value,Dock.Right);line.Children.Add(value);
            line.Children.Add(new TextBlock{Text=r.Label});Results.Children.Add(line);
        }
    }
    ProbeReport? previous;
    async void Identify(object s,RoutedEventArgs e)
    {
        var id=Selected(ProbeChannel);
        if(id=="")return;
        if(!demo && MessageBox.Show("Raise "+Label(id)+" to 100% for nine seconds? Verify this is a fan header. Close other controllers first. Automatic control will be requested at the end.",
            "Identify fan",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        await Poll(new("probe",id));
    }
    async void CancelIdentify(object s,RoutedEventArgs e)
    {if(frame?.Probe is {Seconds:>0} r)await Poll(new("reset",r.Channel));}
    void ReviewMatch(object s,RoutedEventArgs e)
    {
        if(frame?.Probe is not {Candidate:string rpm} report)return;
        Navigate(3);Channel.SelectedValue=report.Channel;
        if(Selected(Channel)==report.Channel)Tach.SelectedValue=rpm;
    }
    async void FaultDemo(object s,RoutedEventArgs e)
    {
        if(!demo)return;
        await Poll(new("mismatch"));
        Fault.Content=Fault.Content.ToString()=="Simulate RPM gap"?"Clear RPM gap":"Simulate RPM gap";
    }
}
