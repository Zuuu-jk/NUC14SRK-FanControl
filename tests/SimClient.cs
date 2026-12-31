// No service API, registry write, DLL or device is used by this test harness.
namespace GHelper.Fan {
internal sealed class NucFanClient:IDisposable {
  internal static bool Pending,Supported=true;
  internal static ServiceHealth Health=ServiceHealth.Ready;
  internal static int checks;
  internal static Task<ServiceHealth> CheckAsync(){checks++;return Task.FromResult(Health);}
  internal const int Stopped=1,Active=4;
  internal static int state=1,pulses,stops;
  internal int State=>state;
  internal struct Snapshot {
    internal int Pid,Version,Error,Mode,Phase,Remaining,ResetReturn,PeakCpu,PeakGpu;
    public string Description=>"unexpected error";
  }
  static Snapshot s;
  internal static Snapshot Read()=>s;
  internal static string ReadCurve(int pid)=>Ui.Pick("输出 60%","Output 60%");
  internal static string last="";
  internal void Start(string verb) {
    if(state!=Stopped)throw new Exception("already active");
    last=verb;state=Active;
    s=new Snapshot{Version=1,Error=0,Mode=0,Pid=s.Pid+1,Phase=verb=="monitor"?8:2};
    if(verb=="auto") {Pending=false;state=Stopped;s.Phase=6;}
  }
  internal void Pulse(){
    pulses++;
    if(last.StartsWith("track:")) {
       Pending=true;s.Phase=4;s.PeakCpu=2400;s.PeakGpu=2600;s.Remaining=0;
    }
    if(last.StartsWith("max")) {
       Pending=true;s.Phase=4;s.PeakCpu=3800;s.PeakGpu=4100;s.Remaining=int.Parse(last.Substring(3));
    }
  }
  internal static void Finish(){state=Stopped;s.Phase=6;s.ResetReturn=Pending?1:0;Pending=false;}
  internal void Stop() {
    if (state!=Active) throw new Exception("duplicate stop");
    stops++;Finish();
  }
  public void Dispose(){}
  internal static Task Install()=>throw new Exception();
}
}
namespace GHelper {
using C=GHelper.Fan.NucFanClient;
static class SimClient {
    static int hits;
    static void Check(bool expected) {hits++;if(!expected)throw new Exception("check "+hits);}
    static int Main() {
        try {
          using var fan=new FanControl();
          var issues=new List<string>();
          fan.Error+=issues.Add;
          Check(!fan.CanChange && !fan.CanClick && !fan.Installed);
          fan.Tick(false,false);
          Check(C.checks==0 && C.last=="");
          foreach (var health in new[]{ServiceHealth.Missing,ServiceHealth.Upgrade,ServiceHealth.BadPackage,
              ServiceHealth.WrongDriver,ServiceHealth.WrongModel,ServiceHealth.Conflict,ServiceHealth.Failed}) {
            C.Health=health;
            fan.Reload();fan.Tick(true,false);
            Check(!fan.CanChange && fan.CanClick && !fan.Installed && fan.Health==health);
            Check(fan.NeedsSetup==(health is ServiceHealth.Missing or ServiceHealth.Upgrade));
            Check((fan.Issue==null)==fan.NeedsSetup);
            fan.Toggle(15);
            fan.BeginCurve(CurveProfile.Encode(CurveDialog.Recommended));
            fan.Tick(true,false);
            Check(C.last=="" && fan.Idle && !C.Pending && !fan.InControl);
          }
          C.Health=ServiceHealth.Upgrade;fan.Reload();fan.Tick(true,false);
          C.Pending=true;fan.Tick(true,false);
          Check(fan.CanRestore && !fan.Installed && fan.ButtonText=="恢复自动");
          fan.RestoreOnly();fan.Tick(true,false);fan.Tick(true,false);
          Check(!C.Pending && C.last=="auto" && fan.Idle && !fan.CanChange);
          C.Health=ServiceHealth.Ready;fan.Reload();fan.Tick(true,false);
          Check(fan.Installed && fan.CanChange && fan.CanClick);
          foreach(int bad in new[]{0,10,14,16,61,301}) {
            fan.Toggle(bad);
            Check(!fan.InControl && C.last=="monitor");
          }
          foreach(var (oldDuration,expected) in new[]{(10,15),(15,15),(60,60),(300,300),(0,60),(12,60)}){
            FakeRegistry.Seconds=oldDuration;
            Check(Preferences.Seconds==expected);
          }
          foreach(int sec in new[]{15,60,300}) {
            fan.Tick(true,false);fan.Tick(true,false);
            Check(fan.CanChange && C.last=="monitor" && !C.Pending);
            int prevStops=C.stops;
            fan.Toggle(sec);
            Check(!fan.CanChange && !fan.CanClick);
            fan.Tick(true,false);fan.Tick(true,false);fan.Tick(true,false);
            Check(C.last=="max"+sec && C.stops==prevStops+1 && C.Pending && fan.InControl && !fan.CanChange);
            Check(fan.Countdown==$"{sec/60}:{sec%60:00}" && fan.ButtonText=="恢复自动");
            Ui.SetEnglish(true);
            Check(fan.ButtonText=="Restore auto" && fan.Countdown==$"{sec/60}:{sec%60:00}" && C.last=="max"+sec && fan.InControl);
            Ui.SetEnglish(false);
            if (sec==15) C.Finish(); else if (sec==60) fan.Toggle(sec); else fan.Tick(false,true);
            fan.Tick(false,false);
            Check(!C.Pending && fan.Checking && !fan.CanClick);
            fan.Verify(new(61,44,3800,1700),Environment.TickCount64);
            Check(fan.Checking);
            fan.Verify(new(61,44,1000,1100),Environment.TickCount64);
            Check(!fan.Checking && fan.CanChange && fan.Idle);
          }
          foreach(var stop in new[]{"service","button","exit","tray"}) {
            string verb=CurveProfile.Encode(new int[]{60,60,60,80,95,100});
            Check(verb=="track:60:60:60:80:95:100" && CurveProfile.Valid(verb));
            fan.Tick(true,false); fan.Tick(true,false);
            fan.BeginCurve(verb);
            Check(fan.OnCurve && !fan.CanChange && !fan.CanClick);
            fan.Tick(true,false);fan.Tick(true,false);fan.Tick(true,false);
            Check(fan.OnCurve && C.Pending && fan.CurveText=="输出 60%" && C.last==verb);
            Check(fan.ButtonText=="恢复自动" && !fan.CanChange && fan.CanRestore && fan.Countdown=="");
            Ui.SetEnglish(true);
            fan.Tick(true,false);
            Check(Preferences.English && C.last==verb && C.Pending && fan.OnCurve && fan.CanRestore &&
                  fan.ButtonText=="Restore auto" && fan.CurveText=="Output 60%" && fan.Countdown=="");
            Ui.SetEnglish(false);
            fan.Tick(true,false);
            Check(!Preferences.English && C.last==verb && C.Pending && fan.OnCurve && fan.CanRestore &&
                  fan.ButtonText=="恢复自动" && fan.CurveText=="输出 60%" && fan.Countdown=="");
            int first=C.pulses;
            for(int tick=0;tick<2000;tick++)fan.Tick(false,false);
            Check(C.Pending && C.pulses==first+2000 && fan.Countdown=="");
            if (stop=="service") C.Finish(); else if (stop=="button") fan.Toggle(60);
            else if (stop=="tray") fan.RestoreOnly(); else fan.Tick(false,true);
            fan.Tick(false,false);
            Check(!C.Pending && fan.Checking && !fan.CanClick && !fan.OnCurve);
            fan.Verify(new(61,43,1000,900),Environment.TickCount64);
            fan.RestoreOnly();
            Check(fan.Idle && fan.CanChange && !fan.CanRestore);
          }
          FakeRegistry.Command="curve:180:62:66:78:87:100";
          var old=CurveProfile.Load();
          Check(old.SequenceEqual(new[]{62,66,78,87,95,100}));
          FakeRegistry.Command="curve:300:65:77:90:97:100";
          old=CurveProfile.Load();
          Check(old.SequenceEqual(new[]{65,77,90,97,97,100}));
          FakeRegistry.Command="curve6:60:60:65:75:85:91:100";
          old=CurveProfile.Load();
          Check(old.SequenceEqual(new[]{60,65,75,85,91,100}));
          CurveProfile.Save(CurveProfile.Encode(old));
          Check(FakeRegistry.Command=="track:60:65:75:85:91:100" && CurveProfile.Load().SequenceEqual(old));
          FakeRegistry.Command=null;
          foreach(string invalid in new[]{"curve6:60:59:65:75:90:95:100","curve6:60:65:61:75:90:95:100","curve6:10:60:60:60:60:95:100",
            "curve6:300:60:65:75:90:95:99","curve6:301:60:65:75:90:95:100","curve6:10:60:65:75:90:95:100:0","curve6:010:60:65:75:90:95:100",
            "curve6:60:60:65:75:90:95:","curve6:60:60:65:75:90:95","curve6:-5:60:65:75:90:95:100","curve6:60:60:65:75:90:95:100X",
            "curve6:60:60:60:75:80:89:100","curve:180:62:66:78:87:100","max10",
            "track:60:65:75:90:95","track:59:65:75:90:95:100","track:60:65:75:90:95:100:1","track:60:65:75:85:89:100",
            "track:60:65:75:90:95:99","track:65:60:75:90:95:100","track:060:65:75:90:95:100","curve6:300:60:65:75:90:95:100"})
          {fan.BeginCurve(invalid);Check(fan.Idle && !CurveProfile.Valid(invalid));}
          fan.Tick(true,false);fan.Tick(false,false);fan.Tick(false,false);
          Check(fan.Idle && fan.MonitorIssue==null);
          C.Pending=true;fan.Tick(true,false);
          Check(!fan.CanChange && fan.ButtonText=="恢复自动");
          fan.Toggle(15);fan.Tick(true,false);fan.Tick(false,false);
          Check(C.last=="auto" && !C.Pending && fan.CanChange && issues.Count==0);
          foreach(int profile in new[]{2,0,1}){
             Check(Hardware.SetProfile(profile)==0);
             Check(Hardware.request==(0x53564544u,0x00120075u,(uint)profile));
             Check(Hardware.sent==Hardware.Overlay(profile));
          }
          C.Pending=true;
          try {Hardware.SetProfile(1);throw new Exception("not blocked");}catch(InvalidOperationException){}
          try {Hardware.SetProfile(3);throw new Exception("invalid mode");}catch(ArgumentOutOfRangeException){}
          Preferences.AutoStart=true;
          Check(Preferences.AutoStart && FakeRegistry.Command=="\""+Application.ExecutablePath+"\" --tray");
          Ui.SetEnglish(true);
          Check(Preferences.AutoStart && Ui.English && Preferences.English && FakeRegistry.Language=="en");
          Ui.SetEnglish(false);
          Check(Preferences.AutoStart && !Ui.English && !Preferences.English && FakeRegistry.Language=="zh-CN");
          Preferences.AutoStart=false;
          Check(!Preferences.AutoStart && FakeRegistry.Command==null);
          var previous=Hardware.request;
          foreach(var (mask,id,profile) in new[]{(1,0,-1),(2,1,2),(4,2,0),(8,3,1),(16,4,-1),(0,99,-1),(6,6,-1)}) {
              FakeRegistry.ACMode=id;
              FakeRegistry.SelectedMode=null;
              Check(Preferences.ArmouryProfile()==profile);
              FakeRegistry.SelectedMode=mask;
              FakeRegistry.ACMode=0;
              Check(Preferences.ArmouryProfile()==profile);
          }
          FakeRegistry.SelectedMode=null; FakeRegistry.ACMode=null;
          Check(Preferences.ArmouryProfile()==null && Hardware.request==previous && FakeRegistry.Command==null);
          Console.WriteLine($"PASS {hits} checks incl. preflight, upgrade recovery, 15/60/300 s, fan sequencing, profiles, Armoury mapping and login toggle");
          return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
static class FakeRegistry {
  internal static bool LegacyExists(string path)=>false;
  internal static string? Command;
  internal static string? Language;
  internal static int? SelectedMode, ACMode, Seconds;
  internal static object? GetValue(string path,string name,object? unused)=>name switch {
    "SelectedMode"=>SelectedMode,"ThrottleModeOnAC"=>ACMode,"Language"=>Language,"Seconds"=>Seconds,_=>Command
  };
  internal static void SetValue(string path,string name,object data) {
    if(name=="Language") Language=(string)data;
    else if (name=="Seconds") Seconds=(int)data;
    else Command=(string)data;
  }
  internal static FakeKey CurrentUser=>new();
}
class FakeKey:IDisposable {
  public FakeKey OpenSubKey(string sub,bool write)=>this;
  public void DeleteValue(string name,bool throws)=>FakeRegistry.Command=null;
  public void Dispose(){}
}
}
