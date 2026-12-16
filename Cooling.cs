global using System;
global using System.IO;
global using System.Linq;
global using System.Collections.Generic;
global using System.Threading;
global using System.Threading.Tasks;
global using System.Diagnostics;
global using System.Text.Json;
using System.Security.Principal;
using LibreHardwareMonitor.Hardware;

namespace FanMan;

public record Reading(string Id, string Device, string Name, string Unit, double? Value, bool Writable=false);
public record Policy(string Source, int[] Points, int Delay, string Rpm="", string Second="", int Band=0,
    int[]? Temperatures=null, int? FixedPercent=null)
{
    static readonly int[] DefaultTemperatures=[30,40,50,60,70,80];
    public int[] Knots() => Temperatures ?? DefaultTemperatures;
    public string Describe() => FixedPercent is int fixedSpeed
        ? $"Fixed {fixedSpeed}%"
        : string.Join("   ",Knots().Zip(Points,(t,s)=>$"{t}°/{s}%"));

    public void Validate()
    {
        if (Delay is <0 or >60 || Band is <0 or >8 || string.IsNullOrEmpty(Source) ||
            Rpm==null || Second==null)throw new Exception("Check sensor selections, cooldown (0 to 60 s) and hysteresis (0 to 8°C).");
        if(FixedPercent is <35 or >100)throw new Exception("Enter a fixed speed from 35 to 100%.");
        var t=Knots();
        if(Points==null||Points.Length!=t.Length||t.Length is <2 or >12)
            throw new Exception("A curve needs 2 to 12 temperature and speed pairs.");
        if(t[0]<20 || t[^1]!=80 || t.Skip(1).Where((x,i)=>x<=t[i]).Any())
            throw new Exception("Temperatures must increase from left to right within 20 to 80°C.");
        if(Points[0]<35 || Points[^1]!=100 || !Points.SequenceEqual(Points.Order()))
            throw new Exception("Speeds must stay level or rise from 35 to 100%. The last point is 80°C at 100%.");
    }
    public double Request(double temp)
    {
        if(FixedPercent is int value)return value;
        var t=Knots();
        if(temp<=t[0])return Points[0];
        for(int i=1;i<t.Length;i++)
        {
            if(temp<=t[i])
                return Points[i-1]+(Points[i]-Points[i-1])*(temp-t[i-1])/(t[i]-t[i-1]);
        }
        return 100;
    }
    public int Target(double t) => (int)Math.Ceiling(Math.Clamp(Math.Max(2*t-60,Request(t)),35,100));
}
public record Command(string Action,string Id="",Policy? Rule=null,Dictionary<string,Policy>? Group=null);
public record Frame(Reading[] Data,Dictionary<string,int> Targets,string[] Issues,bool Admin,bool Demo, ProbeReport? Probe=null, bool Accepted=false, Dictionary<string,string>? Limits=null,Dictionary<string,int>? Floors=null);
public record Output(Action<int> Set, Action Reset, int Floor, string? Guard=null);
public class Loop(Policy rule)
{
    public Policy Rule=rule;
    public int Speed=-1, Zeros;
    long? falling;
    double held;
    public int Demand(double temperature)
    {
        // A falling temperature must clear the dead band before reducing speed.
        held = Math.Max(temperature,Math.Min(held,temperature+Rule.Band));
        return Rule.Target(held);
    }
    public int Next(int desired,long now)
    {
        if(desired>=Speed){falling=null;return desired;}
        falling??=now;
        return now-falling<Rule.Delay*1000 ? Speed : Math.Max(desired,Speed-3);
    }
}

public sealed class Cooling : IDisposable
{
    public static bool Elevated=>new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    readonly Computer? pc;
    readonly bool demo;
    readonly bool admin=Elevated;
    readonly Dictionary<string,Reading> rows=new();
    internal readonly Dictionary<string,Output> outputs=new();
    readonly Dictionary<string,Loop> rules=new();
    readonly HashSet<string> owned=new(), denied=new();
    readonly List<string> errors=new(), startup=new();
    readonly List<Nvidia> cards=new();
    readonly Dictionary<string,int> simulated=new();
    readonly Dictionary<string,int> gaps=new();
    long last;
    int tick;
    internal Func<long> Clock=()=>Environment.TickCount64;
    ProbeRun? probe;
    ProbeReport? report;
    bool injectMismatch;
    public Cooling(bool simulate)
    {
        demo=simulate;
        if(demo)return;
        try {cards.AddRange(Nvidia.Discover(startup));}
        catch(Exception e){startup.Add("NVIDIA interface: "+e.Message);}
        pc=new Computer{IsCpuEnabled=true,IsGpuEnabled=true,IsMotherboardEnabled=true,
            IsControllerEnabled=true,IsStorageEnabled=true,IsMemoryEnabled=true};
        try{pc.Open();}catch(Exception e){startup.Add("Hardware scan: "+e.Message);}
    }
    void Add(Reading r) => rows[r.Id]=r;
    void Scan(IHardware hw)
    {
        try
        {
            hw.Update();
            foreach(var s in hw.Sensors)
            {
                string unit=s.SensorType switch{
                    SensorType.Fan=>"RPM", SensorType.Control=>"%", SensorType.Temperature=>"°C",
                    SensorType.Power=>"W", SensorType.Load=>"load", _=>""};
                if(unit=="")continue;
                bool nv=hw.HardwareType.ToString()=="GpuNvidia";
                if(nv && (unit=="%" || unit=="RPM") && cards.Count>0 && cards.All(c=>c.Count>0))continue;
                var id=s.Identifier.ToString();
                var value=s.Value is float v && float.IsFinite(v)?(double?)v:null;
                var control=s.Control;
                bool supported=unit=="%" && !nv && control!=null && control.MaxSoftwareValue>=100 &&
                    (hw.HardwareType.ToString() is "SuperIO" or "GpuAmd" or "Cooler" or "EmbeddedController" ||
                     hw.Identifier.ToString().Contains("controller",StringComparison.OrdinalIgnoreCase)) &&
                    !s.Name.Contains("pump",StringComparison.OrdinalIgnoreCase) && !s.Name.Contains("flow",StringComparison.OrdinalIgnoreCase);
                if(supported && control!=null)
                {
                    var guard=hw.HardwareType.ToString()=="GpuAmd"?hw.Identifier.ToString():null;
                    outputs[id]=new Output(x=>control.SetSoftware(x),()=>control.SetDefault(),
                        Math.Max(45,(int)Math.Ceiling(control.MinSoftwareValue)),guard);
                }
                Add(new(id,hw.Name,s.Name,unit,value,supported && admin && !denied.Contains(id)));
            }
        }
        catch(Exception e){errors.Add(hw.Name+" scan: "+e.Message);}
        foreach(var child in hw.SubHardware)Scan(child);
    }
    internal Output? TestOutput;
    void Simulate()
    {
        double t=++tick/9.0;
        Add(new("cpu","Processor","CPU package","°C",54+13*Math.Sin(t)));
        Add(new("gpu","Graphics","GPU core","°C",58+12*Math.Cos(t)));
        Add(new("hot","Graphics","Hot spot","°C",69+12*Math.Cos(t)));
        Add(new("ssd","NVMe","Drive","°C",39+3*Math.Sin(t)));
        Add(new("p","Graphics","Board power","W",180+70*Math.Cos(t)));
        for(int i=0;i<10;i++)
        {
            string id="fan"+i, device=i<2?"Graphics":"Mainboard";
            string name=i<2?"GPU fan "+(i+1):i==2?"CPU fan":i==3?"Pump":"System fan "+(i-3);
            var speed=simulated.GetValueOrDefault(id, i==3?100:52+(int)(10*Math.Sin(t+i*.3)));
            if(i!=3)outputs[id]=TestOutput??new Output(v=>simulated[id]=v,()=>simulated.Remove(id),40,i<2?"gpu":null);
            Add(new(id,device,name,"%",speed,i!=3 && !denied.Contains(id)));
            Add(new(id+"/rpm",device,name,"RPM",injectMismatch && i==1 ? 4550 : speed*(i<2?32:23)+12*Math.Sin(t)));
        }
    }
    void Release(string id)
    {
        if(probe?.Channel==id)
        {
            report=probe.Report(0,true);
            probe=null;
        }
        rules.Remove(id);
        if(!owned.Contains(id))return;
        try{outputs[id].Reset();owned.Remove(id);}
        catch(Exception e){errors.Add("Reset pending for "+id+". "+e.Message+" Verify cooling and restart if needed.");}
    }
    public void Stop()
    {
        foreach(var id in rules.Keys.Concat(owned).Distinct().ToArray())Release(id);
    }
    double Temperature(string source)
    {
        var values=rows.Values.Where(x=>x.Unit=="°C" && (source=="max" || x.Id==source) &&
            x.Value is >0 and <=130).Select(x=>x.Value!.Value).ToArray();
        if(values.Length==0)throw new Exception("Temperature source is unavailable.");
        return values.Max();
    }
    double DrivingTemp(Policy rule,Output output)
    {
        double temp=Temperature(rule.Source);
        if(rule.Second!="")temp=Math.Max(temp,Temperature(rule.Second));
        if(output.Guard is string guard)
        {
            var core=guard.StartsWith("/")?rows.Values.FirstOrDefault(x=>x.Id.StartsWith(guard+"/") && x.Unit=="°C" && x.Name.Contains("Core"))?.Id:guard;
            if(core==null)throw new Exception("GPU temperature unavailable.");
            temp=Math.Max(temp,Temperature(core));
        }
        var cpu=rows.Values.Where(x=>x.Unit=="°C" && x.Name.Contains("CPU Package",StringComparison.OrdinalIgnoreCase));
        if(output.Guard==null)foreach(var c in cpu)temp=Math.Max(temp,Temperature(c.Id));
        if(temp>=85)throw new Exception("Temperature limit reached.");
        return temp;
    }
    public Frame Step(Command cmd)
    {
        errors.Clear();errors.AddRange(startup);
        rows.Clear();
        long now=Clock();
        bool accepted=false;
        if(demo && cmd.Action=="mismatch")injectMismatch=!injectMismatch;
        if(cmd.Action=="all" || (last!=0 && now-last>6500))
        {
            if(cmd.Action!="all" && rules.Count>0)errors.Add("Polling paused. Automatic control requested.");
            Stop();
        }
        last=now;
        if(cmd.Action=="reset")Release(cmd.Id);
        if(probe!=null && now>=probe.End)
        {
            // Stop first, even if the next hardware scan blocks.
            var completed=probe;
            probe=null;
            Release(completed.Channel);
            report=completed.Report(0,false);
        }
        foreach(var id in owned.Except(rules.Keys).ToArray())Release(id);
        if(demo)Simulate();
        else
        {
            if(pc!=null)foreach(var hw in pc.Hardware)Scan(hw);
            foreach(var card in cards)
            {
                try{card.Sample(Add,outputs,admin,denied);}
                catch(Exception e){errors.Add(card.Name+": "+e.Message);}
            }
        }
        foreach(var group in rows.Values.Where(r=>r.Unit=="RPM" && (r.Id.StartsWith("nv/") || (demo && r.Device=="Graphics")) && r.Value!=null).GroupBy(r=>demo?"demo":r.Id.Split('/')[1]))
        {
            gaps[group.Key]=group.Max(x=>x.Value)-group.Min(x=>x.Value)>=800?gaps.GetValueOrDefault(group.Key)+1:0;
            if(gaps[group.Key]>=5)errors.Add(group.First().Device+" fan gap exceeds 800 RPM. Check fan operation and individual curves.");
        }
        if(probe!=null)
        {
            probe.Sample(rows.Values);
            report=probe.Report(Math.Max(1,(int)Math.Ceiling((probe.End-now)/1000.0)),false);
        }
        Dictionary<string,Policy>? pending=null;
        if(cmd.Action is "apply" or "group" or "probe")
        {
            try
            {
                if(probe!=null)throw new Exception("Finish the active identification test first.");
                if(owned.Except(rules.Keys).Any())throw new Exception("Resolve the pending reset first.");
                if(cmd.Action=="probe")
                {
                    if(rules.ContainsKey(cmd.Id))throw new Exception("Restore this channel before testing it.");
                    if(!rows.Values.Any(r=>r.Unit=="RPM" && r.Value!=null))throw new Exception("No RPM readings available.");
                    pending=new(){[cmd.Id]=new("max",[100,100,100,100,100,100],0)};
                }
                else pending=cmd.Action=="group" ? cmd.Group :
                    new(){[cmd.Id]=cmd.Rule??throw new Exception("Missing profile")};
                if(pending==null || pending.Count is 0 or >64)throw new Exception("Invalid number of channels.");
                foreach(var (key,p) in pending)
                {
                    if(!rows.TryGetValue(key,out var r)||!r.Writable||!outputs.ContainsKey(key))
                        throw new Exception("Channel unavailable or read only: "+key);
                    p.Validate();
                    if(p.Rpm!="" && (!rows.TryGetValue(p.Rpm,out var tach)||tach.Unit!="RPM"||tach.Value==null))
                        throw new Exception("Paired RPM missing: "+p.Rpm);
                    DrivingTemp(p,outputs[key]);
                }
                if(cmd.Action=="probe")
                {
                    probe=new ProbeRun(cmd.Id,now+9000,rows.Values);
                    report=probe.Report(9,false);
                }
                foreach(var (key,p) in pending)rules[key]=new Loop(p);
                accepted=true;
            }
            catch(Exception e){errors.Add(e.Message);pending=null;}
        }
        var limits=new Dictionary<string,string>();
        foreach(var (id,loop) in rules.ToArray())
        {
            try
            {
                if(!rules.ContainsKey(id))continue;
                if(!rows.TryGetValue(id,out var r)||!r.Writable)throw new Exception("Channel disappeared.");
                var output=outputs[id];
                double temp=DrivingTemp(loop.Rule,output);
                if(loop.Rule.Rpm!="")
                {
                    if(!rows.TryGetValue(loop.Rule.Rpm,out var tach)||tach.Unit!="RPM"||tach.Value==null)
                        throw new Exception("Paired RPM sensor lost.");
                    loop.Zeros=tach.Value<=0?loop.Zeros+1:0;
                    if(loop.Zeros>=5)throw new Exception("Possible stall.");
                }
                var demand=loop.Demand(temp);
                int speed=loop.Next(Math.Max(output.Floor,demand),now);
                int requested=(int)Math.Ceiling(loop.Rule.Request(temp));
                if(speed>requested)
                {
                    limits[id]=speed>Math.Max(output.Floor,demand) ? "Cooldown / gradual slowdown" :
                        output.Floor>demand ? "Channel minimum" :
                        demand>loop.Rule.Target(temp) ? "Hysteresis" : $"Thermal minimum at {temp:F1}°C";
                }
                if(loop.Speed==speed)continue;
                if(id.StartsWith("/"))owned.Add(id); // LHM callbacks can throw after modifying a controller.
                try {output.Set(speed);}
                catch
                {
                    denied.Add(id);
                    rows[id]=r with {Writable=false};
                    throw;
                }
                owned.Add(id);
                loop.Speed=speed;
            }
            catch(Exception e)
            {
                errors.Add(id+" stopped. "+e.Message);
                Release(id);
                if(pending?.ContainsKey(id)==true)
                {
                    accepted=false;
                    foreach(var key in pending.Keys)Release(key);
                    if(pending.Count>1)errors.Add("Automatic control requested for the affected selection.");
                }
            }
        }
        return new(rows.Values.ToArray(),rules.ToDictionary(k=>k.Key,k=>k.Value.Speed),
            errors.Distinct().ToArray(),admin,demo,report,accepted,limits,outputs.ToDictionary(x=>x.Key,x=>x.Value.Floor));
    }
    public void Dispose()
    {
        Stop();
        for(int i=0;i<3 && owned.Count>0;i++){Thread.Sleep(200);Stop();}
        pc?.Close();
    }
}
