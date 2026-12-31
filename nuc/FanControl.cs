// NUC14SRK Fan Control, GPL-3.0-or-later
using NucFanControl.Fan;

namespace NucFanControl;

internal enum ServiceHealth { Checking, Ready, Missing, Upgrade, WrongModel, WrongDriver, Conflict, BadPackage, Failed }

internal sealed class FanControl : IDisposable
{
    // Service instances are mutually exclusive. Always stop the temperature
    // reader and wait for SCM before starting a timed boost.
    NucFanClient? client;
    string command="";
    string queued="";
    bool stopping,stopSent;
    long stopAt, retry, verifySince, started;
    int oldPid;
    bool pending;
    Task<ServiceHealth>? probe;
    internal ServiceHealth Health {get;private set;}
    internal bool Installed => Health==ServiceHealth.Ready;
    internal bool NeedsSetup => Health is ServiceHealth.Missing or ServiceHealth.Upgrade;
    internal bool OnCurve => command.StartsWith(CurveProfile.Prefix,StringComparison.Ordinal) || queued.StartsWith(CurveProfile.Prefix,StringComparison.Ordinal);
    internal bool InControl => OnCurve || command.StartsWith("max",StringComparison.Ordinal) || command=="auto" || queued!="";
    internal string CurveText {get;private set;}="";
    internal bool CanChange => Installed && MonitorIssue==null && !InControl && !pending && verifySince==0;
    internal bool CanClick => !stopping && verifySince==0 && command!="auto" && queued=="" &&
        (pending || InControl || Health!=ServiceHealth.Checking);
    internal bool CanRestore => CanClick && (InControl || pending);
    internal bool Checking => verifySince!=0;
    internal bool Idle => client==null && !InControl && verifySince==0;
    internal string ButtonText => Checking ? Ui.Pick("核对转速…","Checking RPM…") :
        queued!="" ? OnCurve ? Ui.Pick("准备接管…","Starting curve…") : Ui.Pick("正在准备…","Preparing…") :
        InControl && (stopping || command=="auto") ? Ui.Pick("正在恢复…","Restoring…") :
        InControl || pending ? Ui.Pick("恢复自动","Restore auto") :
        MonitorIssue!=null ? Ui.Pick("温度读取异常","Monitor error") :
        Health switch {
            ServiceHealth.Checking=>Ui.Pick("检查兼容性…","Checking…"),
            ServiceHealth.Missing=>Ui.Pick("安装风扇组件","Install fan service"),
            ServiceHealth.Upgrade=>Ui.Pick("更新风扇组件","Update fan service"),
            ServiceHealth.WrongModel=>Ui.Pick("机型或 BIOS 不支持","Unsupported PC"),
            ServiceHealth.WrongDriver=>Ui.Pick("驱动不兼容","Check ASUS driver"),
            ServiceHealth.Ready=>Ui.Pick("双风扇满转","Full speed"),
            _=>Ui.Pick("组件检查失败","Service check failed")
        };
    internal string? Issue => MonitorIssue ?? Health switch {
        ServiceHealth.WrongModel=>Ui.Pick("尚未验证此机型、主板或 BIOS 版本。硬件控制已停用。",
            "This model, board or BIOS has not been verified. Hardware controls are disabled."),
        ServiceHealth.WrongDriver=>Ui.Pick("华硕驱动或诊断库与已验证版本不匹配。请核对兼容性列表。",
            "The ASUS driver or diagnostics library did not match. Check the compatibility list."),
        ServiceHealth.Conflict=>Ui.Pick("已安装的风扇服务路径异常，请检查安装来源。",
            "The installed fan service path is unexpected. Check its installation source."),
        ServiceHealth.BadPackage=>Ui.Pick("未找到匹配的 NucFan.exe。请将同一版本的两个程序解压到同一目录。",
            "Matching NucFan.exe not found. Extract both files from the same release to one folder."),
        ServiceHealth.Failed=>Ui.Pick("无法完成兼容性检查。请核对文件访问权限后重试。",
            "Could not check compatibility. Check file access and try again."),
        _=>null
    };
    internal string Countdown { get; private set; }="";
    internal string? MonitorIssue { get; private set; }
    internal event Action<string>? Error;

    internal FanControl() => Reload();
    internal void Reload()
    {
        if (!Idle) return;
        Health=ServiceHealth.Checking;
        probe=null;
        pending=NucFanClient.Pending;
        MonitorIssue=null;
        retry=0;
    }
    internal void BeginCurve(string verb)
    {
        if (!CanChange || !Installed || !CanClick || !CurveProfile.Valid(verb)) return;
        try
        {
            if (NucFanClient.Pending) {pending=true;return;}
            queued=verb;
            if (client!=null) Stop();
        }
        catch (Exception ex) { Fault(ex.Message); }
    }
    internal void Toggle(int seconds)
    {
        if (!CanClick || seconds is not (15 or 60 or 300)) return;
        try
        {
            if (InControl) { Stop(); return; }
            pending=NucFanClient.Pending;
            if (!pending && !CanChange) return;
            queued=pending ? "auto" : "max"+seconds;
            if (client!=null) Stop();
        }
        catch (Exception ex) { Fault(ex.Message); }
    }
    // A click on the tray command must never start a boost, even if a
    // session ended while the context menu was open.
    internal void RestoreOnly()
    {
        if (!CanRestore) return;
        try
        {
            if (!InControl) {
                pending=NucFanClient.Pending;
                if (!pending) return;
                queued="auto";
            }
            Stop();
        }
        catch (Exception ex) { Fault(ex.Message); }
    }
    void Start(string verb)
    {
        command=verb;
        started=Environment.TickCount64;
        client=new NucFanClient();
        oldPid=NucFanClient.Read().Pid;
        if (client.State!=NucFanClient.Stopped)
        {
            // Only an explicit recovery may stop an existing instance.
            if (verb!="auto" || !NucFanClient.Pending)
                throw new InvalidOperationException(Ui.Pick("风扇服务正忙，请稍后再试。","The fan service is busy. Try again in a moment."));
            oldPid=-1;
            Stop();
            return;
        }
        client.Start(verb);
    }
    void Stop()
    {
        if (client==null || stopping) return;
        stopping=true;
        stopAt=Environment.TickCount64;
        if (client.State==NucFanClient.Active) SendStop();
    }
    void SendStop()
    {
        if (client==null || stopSent) return;
        client.Stop();
        stopSent=true;
    }
    void Release()
    {
        client?.Dispose();
        client=null;
        command="";
        Countdown=CurveText="";
        stopping=stopSent=false;
        pending=NucFanClient.Pending;
    }
    void Fault(string reason)
    {
        bool monitoring=command=="monitor" && queued=="";
        // Never act on a different process if service start failed. If a
        // boost loses communication, withholding the heartbeat releases it.
        queued="";
        Release();
        retry=Environment.TickCount64+8000;
        if (monitoring) MonitorIssue=reason;
        else Error?.Invoke(reason);
    }
    void Complete(NucFanClient.Snapshot s)
    {
        if (s.Pid==oldPid || s.Version!=1) { Fault(Ui.Pick("未收到这次服务的结果，请核对转速。","No result received from this session. Check both fan speeds.")); return; }
        bool monitoring=command=="monitor";
        if (!monitoring && (NucFanClient.Pending || (s.Error==0 && s.Mode!=0)))
        {
            Fault(Ui.Pick("尚未确认恢复自动控制，请点「恢复自动」重试。","Automatic control could not be confirmed. Click “Restore auto” to retry."));
            return;
        }
        if (s.Error!=0) { Fault(s.Description); return; }
        if (!monitoring && s.ResetReturn==1)
            verifySince=Environment.TickCount64;
        Release();
    }
    internal void Verify(Metrics values,long sampleStart)
    {
        if (!Checking || sampleStart<verifySince) return;
        if (values.CpuRpm is >=0 and <3000 && values.GpuRpm is >=0 and <3000) verifySince=0;
    }
    internal void Tick(bool visible,bool exiting)
    {
        try
        {
            long now=Environment.TickCount64;
            if (exiting) queued="";
            if (Checking && now-verifySince>=10000)
            {
                verifySince=0;
                Error?.Invoke(Ui.Pick("恢复命令已发送，尚未确认两把风扇都已降速。请检查负载和转速，若空闲时持续满转请重启。",
                    "The restore command was sent, but we could not confirm both fans slowed down. Check system load and fan speeds. Restart the PC if the fans stay at full speed while idle."));
            }
            if (client!=null)
            {
                int state=client.State;
                if (state==NucFanClient.Stopped) Complete(NucFanClient.Read());
                else
                {
                    if ((command=="monitor" && !visible) || (exiting && command!="auto")) Stop();
                    if (state==NucFanClient.Active)
                    {
                        if (stopping) SendStop();
                        else if (command!="auto")
                        {
                            var s=NucFanClient.Read();
                            if (s.Version==1 && s.Pid!=oldPid &&
                                (command=="monitor" ? s.Phase==8 : s.Phase is 1 or 2 or 3 or 4))
                            {
                                client.Pulse();
                                if (command=="monitor") MonitorIssue=null;
                                else if (s.Phase==4) {
                                    if (OnCurve) CurveText=NucFanClient.ReadCurve(s.Pid);
                                    else Countdown=$"{s.Remaining/60}:{s.Remaining%60:00}";
                                }
                            }
                        }
                    }
                    if ((stopping && now-stopAt>8000) || (state!=NucFanClient.Active && now-started>12000))
                        Fault(Ui.Pick("风扇服务响应超时，请确认风扇状态。","The fan service timed out. Check both fans."));
                    return;
                }
            }
            if (exiting) return;
            pending=NucFanClient.Pending;
            // The recovery verb is intentionally usable with an older service.
            if (queued=="auto") {
                queued="";
                if (pending) Start("auto");
                return;
            }
            if (Health==ServiceHealth.Checking && visible && !pending) {
                probe??=NucFanClient.CheckAsync();
                if (!probe.IsCompleted) return;
                Health=probe.IsCompletedSuccessfully ? probe.Result : ServiceHealth.Failed;
                probe=null;
            }
            if (!Installed) return;
            if (queued!="")
            {
                var next=queued;
                queued="";
                Start(next);
            }
            else if (visible && !pending && now>=retry) Start("monitor");
        }
        catch (Exception ex) { Fault(ex.Message); }
    }
    public void Dispose()
    {
        try { if (command!="auto") Stop(); } catch (Exception) { /* service heartbeat expires */ }
        client?.Dispose();
    }
}
