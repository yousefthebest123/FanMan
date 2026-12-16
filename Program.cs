using System.Windows;
using System.Text;
using System.Net.Http;
namespace FanMan;

static class Program
{
    public const string Version="0.4.0";
    public const string Releases="https://github.com/yousefthebest123/FanMan/releases";
    public static bool Newer(string tag)=>System.Version.TryParse(tag.TrimStart('v'),out var v) && v>System.Version.Parse(Version);
    public static async Task<string> Check()
    {
        using var http=new HttpClient{Timeout=TimeSpan.FromSeconds(10)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FanMan/"+Version);
        using var doc=JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/yousefthebest123/FanMan/releases/latest"));
        var tag=doc.RootElement.GetProperty("tag_name").GetString()!;
        if(!System.Version.TryParse(tag.TrimStart('v'),out _))throw new Exception("Invalid release tag");
        return Newer(tag)?"Update available: "+tag:"Up to date • v"+Version;
    }

    // Isolate hardware from the window. EOF and missed heartbeats release controls.
    static int Worker(bool demo)
    {
        using var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8);
        using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true};
        using var mutex=new Mutex(true,@"Local\FanManHardware"+(demo?Environment.ProcessId:0),out bool free);
        if(!free)return 2;
        using var engine=new Cooling(demo);
        while(true)
        {
            var read=input.ReadLineAsync();
            if(!read.Wait(8000)||read.Result==null)break;
            var cmd=JsonSerializer.Deserialize<Command>(read.Result)!;
            if(cmd.Action=="exit")break;
            output.WriteLine(JsonSerializer.Serialize(engine.Step(cmd)));
        }
        return 0;
    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            bool test=args.Contains("--self-test"),demo=test||args.Contains("--demo");
            if(args.Contains("--worker"))return Worker(demo);
            if(test)Tests.Run();
            var app=new Application();
            return app.Run(new MainWindow(demo,test));
        }
        catch(Exception e)
        {
            if(args.Length==0)MessageBox.Show(e.Message,"FanMan");
            else Console.Error.WriteLine(e);
            return 1;
        }
    }
}

sealed class Session(bool demo)
{
    readonly Process worker=new(){StartInfo=new ProcessStartInfo(Environment.ProcessPath!,
        "--worker"+(demo?" --demo":"")){UseShellExecute=false,CreateNoWindow=true,
        RedirectStandardInput=true,RedirectStandardOutput=true,StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=new UTF8Encoding(false)}};
    public void Start()=>worker.Start();
    public async Task<Frame> Send(Command cmd)
    {
        await worker.StandardInput.WriteLineAsync(JsonSerializer.Serialize(cmd));
        string? result=await worker.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(45));
        if(result==null)throw new Exception("Hardware process closed. Close other FanMan instances and restart.");
        return JsonSerializer.Deserialize<Frame>(result)!;
    }
    public async Task Close()
    {
        worker.StandardInput.Close();
        await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        worker.Dispose();
    }
}
