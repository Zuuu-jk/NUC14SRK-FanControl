// NUC14SRK Fan Control, GPL-3.0-or-later.
// The ATKACPI transport and profile constants follow G-Helper v0.295.
using NucFanControl.Fan;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace NucFanControl;

internal readonly record struct Metrics(int? Cpu, int? Gpu, int? CpuRpm, int? GpuRpm);

internal static class Hardware
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
                                           uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle device, uint io, [In] uint[] input, int inputSize,
                                       [Out] uint[] output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("powrprof.dll", ExactSpelling=true)]
    static extern uint PowerSetActiveOverlayScheme(Guid overlay);

    static SafeFileHandle Open() => CreateFile(@"\\.\ATKACPI",0xc0000000,3,IntPtr.Zero,3,128,IntPtr.Zero);
    static uint? Call(SafeFileHandle device, uint method, uint id, uint value)
    {
        var output=new uint[4];
        if (device.IsInvalid || !DeviceIoControl(device,0x22240c,new uint[]{method,8,id,value},16,
            output,16,out int returned,IntPtr.Zero) || returned<4) return null;
        return output[0];
    }

    static int? Rpm(SafeFileHandle device,uint id)
    {
        uint? status=Call(device,0x53545344,id,0);
        return status is >=0x10000 and <0x10078 ? ((int)status-0x10000)*100 : null;
    }

    // DSTS(0x120075) is a constant 0x10007 on this BIOS, not a mode.
    // Issue one DEVS command per click. No startup or resume profile writer.
    internal static Guid Overlay(int profile) => profile switch
    {
        2 => new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"),
        0 => Guid.Empty,
        1 => new Guid("ded574b5-45a0-4f42-8737-46345c09c238"),
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };

    internal static uint SetProfile(int profile)
    {
        Guid overlay=Overlay(profile);
        if (!NucFanClient.Supported || NucFanClient.Pending)
            throw new InvalidOperationException(Ui.Pick("请先确认机型并恢复风扇自动控制。","Check the PC model and restore automatic fan control first."));
        using var device=Open();
        if (Call(device,0x53564544,0x00120075,(uint)profile)!=1)
            throw new InvalidOperationException(Ui.Pick("华硕接口未确认切档，已保留原来的选择。","ASUS did not confirm the mode change. The previous selection is still shown."));
        return PowerSetActiveOverlayScheme(overlay);
    }

    static int? CpuTemperature()
    {
        const string path=@"HKEY_LOCAL_MACHINE\SOFTWARE\GHelperNUC14Fan";
        if (Registry.GetValue(path,"CpuReading",null) is not byte[] b || b.Length!=16) return null;
        long age=Environment.TickCount64-BitConverter.ToInt64(b,0);
        int temperature=BitConverter.ToInt32(b,8);
        return age is >=0 and <4500 && temperature is >0 and <125 ? temperature : null;
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device,uint sensor,out uint temperature);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlShutdown();

    static int? GpuTemperature()
    {
        try
        {
            if (nvmlInit_v2()!=0) return null;
            try
            {
                if (nvmlDeviceGetHandleByIndex_v2(0,out var gpu)==0 &&
                    nvmlDeviceGetTemperature(gpu,0,out uint t)==0 && t is >0 and <125)
                    return (int)t;
            }
            finally { nvmlShutdown(); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) {}
        return null;
    }

    internal static Metrics Read()
    {
        using var device=Open();
        int? cpuRpm=Rpm(device,0x00110013), gpuRpm=Rpm(device,0x00110014);
        return new(CpuTemperature(),GpuTemperature(),cpuRpm,gpuRpm);
    }
}
