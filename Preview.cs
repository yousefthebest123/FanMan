using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows;
namespace FanMan;

public partial class MainWindow
{
    // Exercise layout in the isolated simulator. Only the app's own visual tree is captured.
    void Preview(string name)
    {
        if(!test || !demo || Environment.GetEnvironmentVariable("FANMAN_PREVIEW")!="1")return;
        UpdateLayout();DrawGraphs();DrawCurve();RenderLab();UpdateLayout();
        var root=(FrameworkElement)Content;
        var bitmap=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream=File.Create(name+".png");
        encoder.Save(stream);
    }
}
