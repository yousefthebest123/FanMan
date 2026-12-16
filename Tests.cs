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
}
