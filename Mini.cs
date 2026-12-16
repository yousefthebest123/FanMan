using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
namespace FanMan;
public partial class MainWindow
{
    Window? mini;
    TextBlock? summary;
    void OpenMini(object s,RoutedEventArgs e)
    {
        if(mini!=null){mini.Activate();return;}
        var strip=new StackPanel{Margin=new Thickness(14,12,14,12)};
        var top=new DockPanel();
        var close=new Button{Content="×",Padding=new Thickness(8,2,8,2),Margin=new Thickness(0)};
        close.Click+=(_,_)=>mini?.Close();DockPanel.SetDock(close,Dock.Right);top.Children.Add(close);
        top.Children.Add(new TextBlock{Text=demo?"FanMan  /  Demo":"FanMan  /  Live",Foreground=Mint,FontWeight=FontWeights.Bold});
        strip.Children.Add(top);
        summary=new TextBlock{Margin=new Thickness(0,6,0,0),FontFamily=new FontFamily("Consolas"),FontSize=14,LineHeight=22};
        strip.Children.Add(summary);
        mini=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,
            Background=Background,Foreground=Foreground,ShowInTaskbar=false,Width=280,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.Manual,Left=SystemParameters.WorkArea.Right-308,
            Top=SystemParameters.WorkArea.Top+30,Content=strip,Icon=Icon,Title="FanMan mini"};
        mini.MouseLeftButtonDown+=(_,args)=>{if(args.ButtonState==MouseButtonState.Pressed)mini?.DragMove();};
        mini.Closed+=(_,_)=>{mini=null;summary=null;};
        RefreshMini();mini.Show();
    }
    void RefreshMini()
    {
        if(frame==null||summary==null)return;
        var rows=frame.Data;
        string Temp(Func<Reading,bool> f)=>Format(rows.Where(x=>x.Unit=="°C"&&f(x)).Max(x=>x.Value),"°C");
        string cpu=Temp(x=>x.Id=="cpu"||x.Id.Contains("cpu/")||x.Name.StartsWith("CPU"));
        string gpu=Temp(x=>x.Id=="gpu"||x.Id.StartsWith("nv/")||x.Name.StartsWith("GPU Core"));
        var fans=rows.Where(x=>x.Unit=="RPM"&&x.Value!=null).Take(4).Select(x=>
            TitleOf(x)[..Math.Min(16,TitleOf(x).Length)].PadRight(17)+Format(x.Value,"RPM"));
        summary.Text="CPU "+cpu+"    GPU "+gpu+"\n"+string.Join("\n",fans)+"\n"+frame.Targets.Count+" active   "+(lastIssue==""?"":"Check alerts");
    }
}
