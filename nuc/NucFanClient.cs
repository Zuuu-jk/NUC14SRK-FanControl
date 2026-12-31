// NUC14SRK extension, 2026-12-31. GPL-3.0-or-later.
using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace NucFanControl.Fan;

internal sealed class NucFanClient : IDisposable
{
    internal const string Name = "GHelperNUC14Fan";
    const string Result = @"HKEY_LOCAL_MACHINE\SOFTWARE\GHelperNUC14Fan";
    // build-local.ps1 pins the service produced by the same build.
    const string ServiceHash = "0000000000000000000000000000000000000000000000000000000000000000";
    const uint Query = 4, StartRight = 16, StopRight = 32, HeartbeatRight = 256;
    IntPtr service;
    internal const int Stopped = 1, Active = 4;
    internal static bool Supported =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS", "SystemProductName", null) as string == "NUC14SRK";
    internal static bool Pending => Registry.GetValue(Result, "Owned", null) is int v && v==1;
    const string ServiceKey=@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\"+Name;
    static readonly string InstalledPath=Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Name,"NucFan.exe");
    static readonly string Package=Path.Combine(AppContext.BaseDirectory,"NucFan.exe");
    static bool Matches(Stream input) => Convert.ToHexString(SHA256.HashData(input))==ServiceHash;
    static bool ValidServicePath(string path) =>
        string.Equals(path,$"\"{InstalledPath}\" --service",StringComparison.OrdinalIgnoreCase);

    // Run on demand on a worker thread. Probe only a pinned binary, never an
    // arbitrary registry command. --check binds the library without fan I/O.
    internal static Task<ServiceHealth> CheckAsync() => Task.Run(() => {
        try {
            if (!Supported) return ServiceHealth.WrongModel;
            var registered=Registry.GetValue(ServiceKey,"ImagePath",null);
            var health=ServiceHealth.Missing;
            if (registered!=null) {
                if (registered is not string cmd || !ValidServicePath(cmd))
                    return ServiceHealth.Conflict;
                health=ServiceHealth.Upgrade;
                if (File.Exists(InstalledPath)) {
                    using var current=File.OpenRead(InstalledPath);
                    if (Matches(current)) health=ServiceHealth.Ready;
                }
            }
            string probe=health==ServiceHealth.Ready ? InstalledPath : Package;
            if (!File.Exists(probe)) return ServiceHealth.BadPackage;
            using var input=File.OpenRead(probe);
            if (!Matches(input)) return ServiceHealth.BadPackage;
            using var process=Process.Start(new ProcessStartInfo(probe,"--check") {
                UseShellExecute=false,CreateNoWindow=true,
                WorkingDirectory=Environment.SystemDirectory
            });
            if (process==null || !process.WaitForExit(6000)) return ServiceHealth.Failed;
            return process.ExitCode switch {
                0=>health, 1=>ServiceHealth.WrongModel, 2=>ServiceHealth.WrongDriver,
                _=>ServiceHealth.Failed
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or Win32Exception or CryptographicException)
        {return ServiceHealth.Failed;}
    });

    [StructLayout(LayoutKind.Sequential)]
    internal struct Snapshot
    {
        public int Version, Pid, Phase, Error, Count, Mode, Cpu, Gpu, PeakCpu, PeakGpu, Remaining;
        public int InitialCpu, InitialGpu, Init, LastError, ModeReturn, Pwm0, Pwm1, ResetReturn;
        public readonly string Description => Error switch
        {
            0 => Ui.Pick("正常","OK"),
            1 => Ui.Pick("本机型号或 BIOS 版本已变化，请重新核对兼容性。","The PC model or BIOS version has changed. Check compatibility again."),
            2 => Ui.Pick("华硕诊断库版本或路径已变化，未加载。","The ASUS diagnostics library was not loaded because its version or path changed."),
            3 => Ui.Pick($"华硕诊断库初始化失败，Windows 错误 {LastError}。",$"ASUS diagnostics failed to initialize. Windows error {LastError}."),
            4 => Ui.Pick($"诊断库返回风扇数 {Count}，预期为 2。",$"ASUS diagnostics reported {Count} fans. Expected 2."),
            5 => Ui.Pick($"测试模式忙或不可用（{Mode}）。请先结束 MyASUS 诊断。",$"Fan test mode is busy or unavailable ({Mode}). Stop MyASUS diagnostics first."),
            6 => Ui.Pick("风扇转速读数无效。","Invalid fan speed reading."),
            7 => Ui.Pick("固件未确认进入风扇测试模式。","The firmware did not confirm entry into fan test mode."),
            8 => Ui.Pick("至少一把风扇未确认调速命令，已停止接管。","Fan control stopped because at least one fan did not confirm the speed command."),
            9 => Ui.Pick("两把风扇未同时达到 3000 RPM，已提前结束。","The session ended early because both fans did not reach 3000 RPM at the same time."),
            10 => Ui.Pick("测试模式已中断，可能有其他程序接管。","Fan test mode was interrupted. Another app may have taken control."),
            11 or 16 => Ui.Pick("尚未确认退出测试模式，请点「恢复自动」重试。若持续失败，请重启电脑。","Fan test mode may still be active. Click “Restore auto” to retry. Restart the PC if the problem persists."),
            12 => Ui.Pick("界面连续 5.5 秒未响应，已提前结束。","The session ended early because the panel stopped responding for 5.5 seconds."),
            13 => Ui.Pick("服务不支持这条指令，请确认双风扇面板和服务属于同一版本。","The service does not support this command. Check that the panel and service versions match."),
            14 => Ui.Pick("服务无法保存状态，已取消。","The operation was canceled because the service could not save its state."),
            17 => Ui.Pick("CPU 温度读数无效，无法继续曲线控制。","Fan curve stopped due to an invalid CPU temperature reading."),
            18 => Ui.Pick("无法取得有效的 NVIDIA GPU 温度，无法继续曲线控制。","Fan curve stopped because no valid NVIDIA GPU temperature was available."),
            19 => Ui.Pick("至少一把风扇没有正常提速，已中止曲线控制。请核对转速。","Fan curve stopped because at least one fan did not speed up as expected. Check both fan speeds."),
            20 => Ui.Pick("CPU 达到 102°C 或 GPU 达到 88°C，已中止曲线控制。请检查散热和负载。","Fan curve stopped because the CPU reached 102°C or the GPU reached 88°C. Check cooling and system load."),
            _ => Ui.Pick("服务发生错误，请检查当前风扇状态。","The fan service encountered an error. Check both fans.")
        };
    }
    internal static string ReadCurve(int pid)
    {
        if (Registry.GetValue(Result,"CurveState",null) is not byte[] b || b.Length!=32 ||
            BitConverter.ToInt32(b,8)!=pid || Environment.TickCount64-BitConverter.ToInt64(b,0) is <0 or >4500)
            return Ui.Pick("正在读取","Reading…");
        int target=BitConverter.ToInt32(b,20), applied=BitConverter.ToInt32(b,24);
        bool guard=BitConverter.ToInt32(b,28)==1;
        return guard ? Ui.Pick("转速保护 · 满转","Guard · Full speed") :
            target==applied ? Ui.Pick($"输出 {applied}%",$"Output {applied}%") :
            Ui.Pick($"目标 {target}%   输出 {applied}%",$"Target {target}%   Output {applied}%");
    }
    internal static Snapshot Read()
    {
        if (Registry.GetValue(Result,"State",null) is byte[] b && b.Length==Marshal.SizeOf<Snapshot>())
        {
            var s=MemoryMarshal.Read<Snapshot>(b);
            if (s.Version==1) return s;
        }
        return default;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ServiceStatus { public int Type, State, Accept, ExitCode, AppCode, Checkpoint, Hint; }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr OpenSCManager(string? machine, string? db,uint access);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr OpenService(IntPtr manager,string name,uint access);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool StartService(IntPtr service,int count,[In,MarshalAs(UnmanagedType.LPArray,ArraySubType=UnmanagedType.LPWStr)]string[] argv);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool ControlService(IntPtr service,uint code,out ServiceStatus status);
    [DllImport("advapi32.dll",SetLastError=true)]
    static extern bool QueryServiceStatus(IntPtr service,out ServiceStatus status);
    [DllImport("advapi32.dll")]
    static extern bool CloseServiceHandle(IntPtr service);
    static Win32Exception Failure() => new(Marshal.GetLastWin32Error());
    public NucFanClient()
    {
        if (Registry.GetValue(ServiceKey,"ImagePath",null) is not string cmd || !ValidServicePath(cmd))
            throw new InvalidDataException(Ui.Pick("未找到受信任路径下的风扇服务。","Fan service not found at the expected location."));
        IntPtr manager=OpenSCManager(null,null,1);
        if (manager==IntPtr.Zero) throw Failure();
        try
        {
            service=OpenService(manager,Name,Query|StartRight|StopRight|HeartbeatRight);
            if (service==IntPtr.Zero) throw Failure();
        }
        finally { CloseServiceHandle(manager); }
    }
    public void Dispose()
    {
        if (service!=IntPtr.Zero) CloseServiceHandle(service);
        service=IntPtr.Zero;
    }
    internal int State => QueryServiceStatus(service,out var s) ? s.State : throw Failure();
    internal void Start(string verb)
    {
        if (verb is not ("max15" or "max60" or "max300" or "monitor" or "auto") && !CurveProfile.Valid(verb))
            throw new ArgumentOutOfRangeException(nameof(verb));
        // Recovery must remain possible even if the operator replaced the panel.
        using var current=verb=="auto" ? null : File.OpenRead(InstalledPath);
        if (current!=null && !Matches(current))
            throw new InvalidDataException(Ui.Pick("风扇服务已更改，请重新检查。","The fan service changed. Check again."));
        if (!StartService(service,1,new[]{verb})) throw Failure();
    }
    internal void Pulse()
    {
        if (!ControlService(service,128,out _) && Marshal.GetLastWin32Error() is not (1061 or 1062)) throw Failure();
    }
    internal void Stop()
    {
        if (!ControlService(service,1,out _) && Marshal.GetLastWin32Error()!=1062) throw Failure();
    }
    internal static async Task Install()
    {
        if (Pending)
            throw new InvalidOperationException(Ui.Pick("请先恢复自动控制。","Restore automatic control first."));
        using var input=File.OpenRead(Package);
        if (!Matches(input))
            throw new InvalidDataException(Ui.Pick("风扇组件校验失败，已取消操作。","Fan service verification failed. Installation canceled."));
        using var process=Process.Start(new ProcessStartInfo(Package,"--install")
            { UseShellExecute=true, Verb="runas", WindowStyle=ProcessWindowStyle.Hidden });
        if (process is null) throw new InvalidOperationException(Ui.Pick("无法打开组件。","Could not start the fan service installer."));
        await process.WaitForExitAsync();
        if (process.ExitCode!=0) throw new Win32Exception(process.ExitCode);
    }

}
