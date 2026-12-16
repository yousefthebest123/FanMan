namespace FanMan;

public record Response(string Id,string Label,double Before,double Peak)
{
    public double Rise=>Peak-Before;
}
public record ProbeReport(string Channel,int Seconds,bool Interrupted,Response[] Results)
{
    public string? Candidate
    {
        get
        {
            if(Seconds>0 || Interrupted || Results.Length==0 || Results[0].Rise<250)return null;
            return Results.Length==1 || Results[0].Rise-Results[1].Rise>=150 ? Results[0].Id:null;
        }
    }
}

internal sealed class ProbeRun
{
    public readonly string Channel;
    public readonly long End;
    readonly Dictionary<string,Response> samples=new();
    public ProbeRun(string channel,long end,IEnumerable<Reading> rows)
    {
        Channel=channel;End=end;
        foreach(var r in rows.Where(x=>x.Unit=="RPM" && x.Value!=null))
            samples[r.Id]=new(r.Id,r.Device+" / "+r.Name,r.Value!.Value,r.Value.Value);
    }
    public void Sample(IEnumerable<Reading> rows)
    {
        foreach(var r in rows)
            if(samples.TryGetValue(r.Id,out var old) && r.Value is double rpm && rpm>old.Peak)
                samples[r.Id]=old with{Peak=rpm};
    }
    public ProbeReport Report(int seconds,bool canceled)=>new(Channel,seconds,canceled,
        samples.Values.OrderByDescending(r=>r.Rise).ToArray());
}

public record Assignment(string Device,string Name,Policy Rule);
public record Scene(string Name,Dictionary<string,Assignment> Channels);
public sealed class Preferences
{
    public Dictionary<string,string> Aliases {get;set;}=new();
    public List<Scene> Scenes {get;set;}=new();
    public Dictionary<string,int> Alerts {get;set;}=new();
    public int Refresh {get;set;}
    public static Preferences Read(string path)
    {
        if(!File.Exists(path))return new();
        var data=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path));
        if(data?.Aliases==null||data.Scenes==null||data.Alerts==null)throw new InvalidDataException("Invalid settings file");
        foreach(var scene in data.Scenes)
        {
            if(string.IsNullOrWhiteSpace(scene.Name)||scene.Channels.Count==0)throw new InvalidDataException();
            foreach(var pair in scene.Channels.Values)pair.Rule.Validate();
        }
        return data;
    }
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp=path+"."+Guid.NewGuid().ToString("N");
        File.WriteAllText(tmp,JsonSerializer.Serialize(this));
        File.Move(tmp,path,true);
    }
}

internal sealed class ThermalAlarms
{
    readonly HashSet<string> active=new();
    public IEnumerable<string> Check(Reading[] rows,Dictionary<string,int> thresholds)
    {
        active.RemoveWhere(id=>!thresholds.ContainsKey(id));
        foreach(var (id,limit) in thresholds)
        {
            var r=rows.FirstOrDefault(x=>x.Id==id&&x.Unit=="°C");
            if(r?.Value is not double t){yield return "Missing alert sensor: "+id;continue;}
            if(t>=limit)active.Add(id);
            if(t<=limit-3)active.Remove(id);
            if(active.Contains(id))yield return r.Device+" / "+r.Name+" reached "+limit+"°C";
        }
    }
}
