using System.Runtime.InteropServices;
using System.Text;
namespace FanMan;

internal sealed class Nvidia(IntPtr device,uint index,string name,uint count,uint floor,bool allowed)
{
    public string Name=>name;
    public uint Count=>count;
    const string Dll="nvml.dll";
    [DllImport(Dll)] static extern int nvmlInit_v2();
    [DllImport(Dll)] static extern int nvmlDeviceGetCount_v2(out uint n);
    [DllImport(Dll)] static extern int nvmlDeviceGetHandleByIndex_v2(uint i,out IntPtr d);
    [DllImport(Dll)] static extern int nvmlDeviceGetName(IntPtr d,StringBuilder b,uint n);
    [DllImport(Dll)] static extern int nvmlDeviceGetNumFans(IntPtr d,out uint n);
    [DllImport(Dll)] static extern int nvmlDeviceGetMinMaxFanSpeed(IntPtr d,out uint min,out uint max);
    [DllImport(Dll)] static extern int nvmlDeviceGetTemperature(IntPtr d,uint sensor,out uint t);
    [DllImport(Dll)] static extern int nvmlDeviceGetFanSpeed_v2(IntPtr d,uint fan,out uint v);
    [StructLayout(LayoutKind.Sequential)] struct Speed {public uint version,fan,rpm;}
    [DllImport(Dll)] static extern int nvmlDeviceGetFanSpeedRPM(IntPtr d,ref Speed s);
    [DllImport(Dll)] static extern int nvmlDeviceSetFanSpeed_v2(IntPtr d,uint fan,uint speed);
    [DllImport(Dll)] static extern int nvmlDeviceSetDefaultFanSpeed_v2(IntPtr d,uint fan);
    static void Check(int error)
    {
        if(error!=0)throw new Exception(error==4?"NVIDIA denied access (4). Run as administrator. The driver may still restrict control.":"NVIDIA error "+error);
    }
    public static IEnumerable<Nvidia> Discover(List<string> issues)
    {
        if(!NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory,Dll),out var lib))yield break;
        NativeLibrary.SetDllImportResolver(typeof(Nvidia).Assembly,(n,_,_)=>n==Dll?lib:IntPtr.Zero);
        Check(nvmlInit_v2());Check(nvmlDeviceGetCount_v2(out var n));
        for(uint i=0;i<n;i++)
        {
            if(nvmlDeviceGetHandleByIndex_v2(i,out var d)!=0)continue;
            var b=new StringBuilder(128);
            nvmlDeviceGetName(d,b,128);
            if(nvmlDeviceGetNumFans(d,out var fans)!=0 || fans>32)fans=0;
            bool ok=nvmlDeviceGetMinMaxFanSpeed(d,out var lo,out var hi)==0 && hi==100 && lo<=100 &&
                NativeLibrary.TryGetExport(lib,"nvmlDeviceSetDefaultFanSpeed_v2",out _) &&
                NativeLibrary.TryGetExport(lib,"nvmlDeviceSetFanSpeed_v2",out _);
            if(fans>0&&!ok)issues.Add(b+" • GPU control limits unavailable. Monitoring only.");
            yield return new Nvidia(d,i,b.ToString(),fans,lo,ok);
        }
    }
    public void Sample(Action<Reading> add,Dictionary<string,Output> outputs,bool admin,HashSet<string> denied)
    {
        string key="nv/"+index+"/";
        var core=nvmlDeviceGetTemperature(device,0,out var t)==0?(double?)t:null;
        add(new(key+"core",name,"GPU core (NVML)","°C",core));
        for(uint i=0;i<count;i++)
        {
            uint fan=i;
            var id=key+i;
            Speed s=new(){version=0x100000c,fan=i};
            double? rpm=null;
            try{if(nvmlDeviceGetFanSpeedRPM(device,ref s)==0)rpm=s.rpm;}catch(EntryPointNotFoundException){}
            double? pct=nvmlDeviceGetFanSpeed_v2(device,i,out var v)==0?v:null;
            string label="GPU fan "+(i+1);
            add(new(id+"/rpm",name,label,"RPM",rpm));
            add(new(id,name,label,"%",pct,allowed && admin && !denied.Contains(id) && pct!=null && core!=null));
            outputs[id]=new(x=>Check(nvmlDeviceSetFanSpeed_v2(device,fan,(uint)x)),
                ()=>Check(nvmlDeviceSetDefaultFanSpeed_v2(device,fan)),Math.Max(35,(int)floor),key+"core");
        }
    }
}
