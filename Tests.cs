namespace FanMan;
static class Tests
{
    public static void Assert(bool ok){if(!ok)throw new Exception("Desktop check failed");}
    public static void Run()
    {
        Assert(Program.Newer("v0.10.0")&&!Program.Newer("v0.1.9")&&!Program.Newer("bad"));
        var rule=new Policy("cpu",[40,45,55,68,82,100],4);
        Assert(rule.Target(45)==50 && rule.Target(80)==100);
        var l=new Loop(rule){Speed=90};
        Assert(l.Next(50,0)==90 && l.Next(50,5000)==87 && l.Next(100,5100)==100);
        EditorChecks(rule);
        Advanced(rule);
        using var c=new Cooling(true);
        Assert(c.Step(new("poll")).Data.Count(x=>x.Unit=="RPM")==10);
        Assert(c.Step(new("apply","fan3",rule)).Targets.Count==0);
        Assert(c.Step(new("apply","fan1",rule with {Source="unknown"})).Targets.Count==0);
        Assert(c.Step(new("apply","fan1",rule with {Points=[50,45,35,35,35,35]})).Targets.Count==0);
        Assert(c.Step(new("apply","fan0",rule)).Targets.Count==1);
        Assert(c.Step(new("apply","fan1",rule)).Targets.Count==2);
        Assert(c.Step(new("reset","fan1")).Targets.Count==1);
        Assert(c.Step(new("all")).Targets.Count==0);
        int resets=0;
        c.TestOutput=new Output(_=>throw new Exception("NVIDIA denied access (4)"),()=>resets++,35);
        var result=c.Step(new("apply","fan0",rule));
        Assert(result.Targets.Count==0 && resets==0 && result.Issues.Single().Contains("denied"));
        Assert(!c.Step(new("poll")).Data.Single(x=>x.Id=="fan0").Writable);
        c.TestOutput=new Output(_=>{},()=>resets++,35);
        Assert(c.Step(new("apply","fan2",rule)).Targets.Count==1);
        c.TestOutput=new Output(_=>throw new Exception("driver failure"),()=>resets++,35);
        Assert(c.Step(new("apply","fan2",rule)).Targets.Count==0 && resets==1);
    }

    static void Advanced(Policy p)
    {
        using var c=new Cooling(true);
        long now=100; c.Clock=()=>now;
        var cmd=new Command("probe","fan0");
        Assert(c.Step(cmd).Targets["fan0"]==100);
        now+=3000;
        Assert(c.Step(new("poll")).Probe?.Seconds==6);
        now+=3000;
        Assert(!c.Step(new("apply","fan1",p)).Accepted);
        now+=3000;
        var done=c.Step(new("poll"));
        Assert(done.Targets.Count==0 && done.Probe?.Candidate=="fan0/rpm");
        Assert(c.Step(cmd).Accepted);
        Assert(c.Step(new("all")).Probe?.Interrupted==true);
        Assert(new ProbeReport("a",0,false,[new("a","A",0,560),new("b","B",0,510)]).Candidate==null);
        Assert(!c.Step(new("probe","fan3")).Accepted);
        Assert(c.Step(cmd).Accepted);
        now+=7000;
        Assert(c.Step(new("poll")).Targets.Count==0);
        var pair=p with{Second="hot",Band=3};
        var mix=c.Step(new("apply","fan4",pair));
        Assert(mix.Targets["fan4"]==pair.Target(mix.Data.Single(x=>x.Id=="hot").Value!.Value));
        c.Step(new("all"));
        var response=new Loop(pair);
        Assert(response.Demand(66)==response.Demand(64));
        Assert(response.Demand(56)<pair.Target(66));
        Assert(!c.Step(new("apply","fan1",pair with{Second="missing"})).Accepted);
        var group=new Dictionary<string,Policy>{{"fan0",p},{"fan1",p with{Rpm="unknown"}}};
        Assert(c.Step(new("group",Group:group)).Targets.Count==0);
        group["fan1"]=p;
        int calls=0,released=0;
        c.TestOutput=new Output(_=>{if(++calls==2)throw new Exception("simulated rejection");},()=>released++,35);
        var result=c.Step(new("group",Group:group));
        Assert(!result.Accepted && result.Targets.Count==0 && released==1);
        var alarm=new ThermalAlarms();
        Dictionary<string,int> limits=new(){{"cpu",80}};
        bool Active(int temp)=>alarm.Check([new("cpu","CPU","Package","°C",temp)],limits).Any();
        Assert(!Active(79)&&Active(80)&&Active(78)&&!Active(77));
        var path=Path.Combine(Path.GetTempPath(),Path.GetRandomFileName());
        try
        {
            var config=new Preferences{Refresh=1,Alerts=limits};
            config.Scenes.Add(new("Gaming",new(){{"fan1",new("Graphics","GPU fan 2",pair)}}));
            config.Save(path);
            Assert(Preferences.Read(path).Scenes.Single().Channels["fan1"].Rule.Second=="hot");
        }
        finally{File.Delete(path);}
        var legacy=JsonSerializer.Deserialize<Policy>("""{"Source":"cpu","Points":[40,45,55,68,82,100],"Delay":4,"Rpm":""}""")!;
        legacy.Validate();
        Assert(legacy.Second=="" && legacy.Band==0);
    }

    static void EditorChecks(Policy rule)
    {
        var flat=rule with {FixedPercent=67};
        flat.Validate();
        Assert(flat.Target(35)==67&&flat.Target(65)==70&&flat.Target(80)==100);
        var curve=rule with {Points=[40,55,85,100],Temperatures=[25,45,65,80]};
        curve.Validate();
        Assert(curve.Target(10)==40&&curve.Target(45)==55&&curve.Target(55)==70);
        Assert(curve.Target(82)==100);
        foreach(var bad in new[]{flat with{FixedPercent=34},flat with{FixedPercent=101},
            curve with{Temperatures=[25,45,45,80]},curve with{Temperatures=[25,45,65,78]},
            curve with{Points=[40,60,100]},curve with{Points=[50,49,78,100]}})
        {
            bool rejected=false;
            try{bad.Validate();}catch{rejected=true;}
            Assert(rejected);
        }
        using var sim=new Cooling(true);
        var group=new Dictionary<string,Policy>{{"fan0",flat with{FixedPercent=93}},{"fan1",curve}};
        var state=sim.Step(new("group",Group:group));
        Assert(state.Accepted&&state.Targets["fan0"]==93&&state.Targets.Count==2);
        sim.Step(new("all"));
        sim.TestOutput=new Output(_=>{},()=>{},96);
        var high=sim.Step(new("apply","fan4",flat));
        Assert(high.Targets["fan4"]==96&&high.Limits!["fan4"]=="Channel minimum");
        var restored=JsonSerializer.Deserialize<Dictionary<string,Policy>>(JsonSerializer.Serialize(group))!;
        Assert(restored["fan0"].FixedPercent==93&&restored["fan1"].Knots()[1]==45);
    }
}
