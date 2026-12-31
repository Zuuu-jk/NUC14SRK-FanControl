// NUC14SRK Fan Control. GPL-3.0-or-later, 2026-12-31.
// Only fixed verbs and validated monotonic profiles. No client paths or raw I/O.
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <winsvc.h>
#include <wtsapi32.h>
#include <wincrypt.h>
#include <bcrypt.h>
#include <sddl.h>
#include <shlobj.h>
#include <string>
#include <memory>
#include <algorithm>
#include <cstdint>
#include <cstdio>
#include "Curve.h"

#pragma comment(lib, "advapi32.lib")
#pragma comment(lib, "crypt32.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "user32.lib")
#pragma comment(lib, "uuid.lib")

using std::wstring;
// Keep the installed service identity so older panels cannot create a second controller.
static wchar_t serviceName[] = L"GHelperNUC14Fan";
constexpr auto displayName = L"NUC14SRK Fan Control";
constexpr auto resultKey = L"SOFTWARE\\GHelperNUC14Fan";
constexpr auto biosKey = L"HARDWARE\\DESCRIPTION\\System\\BIOS";
constexpr auto driverBase = L"\\DriverStore\\FileRepository\\asussci2.inf_amd64_9dcdc4a5c38592f7\\ASUSSystemAnalysis\\";
constexpr auto winioHash = L"4BF174BFEE84DBD528A6DE7E9C307DF9B8E575D9FCFBAAEEE48E716B67A09E55";

static wstring regString(const wchar_t* key, const wchar_t* name) {
    wchar_t val[1024]{};
    DWORD cb = sizeof(val);
    if (RegGetValueW(HKEY_LOCAL_MACHINE, key, name, RRF_RT_REG_SZ|RRF_RT_REG_EXPAND_SZ|RRF_NOEXPAND,
                     nullptr, val, &cb) != ERROR_SUCCESS) return {};
    return val;
}
static bool targetModel() {
    return regString(biosKey, L"SystemProductName") == L"NUC14SRK" &&
           regString(biosKey, L"BaseBoardProduct") == L"NUC14SRB" &&
           regString(biosKey, L"BIOSVersion") == L"SRMTL357.0049.2026.0727.2101";
}

// Pin the currently installed and signature-verified vendor library. A driver
// update must be rechecked, never search the working directory for a DLL.
static HMODULE loadLibraryChecked() {
    const auto expected = wstring(L"\\SystemRoot\\System32") + driverBase + L"AsusSAIO.sys";
    if (_wcsicmp(expected.c_str(), regString(L"SYSTEM\\CurrentControlSet\\Services\\AsusSAIO",L"ImagePath").c_str())) return nullptr;
    wchar_t sys[MAX_PATH];
    const UINT len = GetSystemDirectoryW(sys,MAX_PATH);
    if (!len || len>=MAX_PATH) return nullptr;
    const wstring dll = wstring(sys) + driverBase + L"AsusWinIO64.dll";
    HANDLE f = CreateFileW(dll.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f == INVALID_HANDLE_VALUE) return nullptr;
    HMODULE mod = nullptr;
    const DWORD size = GetFileSize(f,nullptr);
    if (size == 2627632) {
        auto bytes = std::make_unique<BYTE[]>(size);
        BYTE hash[32]{}; DWORD n = 0, cb = sizeof(hash);
        if (ReadFile(f,bytes.get(),size,&n,nullptr) && n==size &&
            CryptHashCertificate2(BCRYPT_SHA256_ALGORITHM,0,nullptr,bytes.get(),size,hash,&cb) && cb==32) {
            wchar_t hex[65]{};
            for (int i=0;i<32;i++) swprintf_s(hex+2*i,3,L"%02X",hash[i]);
            if (!wcscmp(hex,winioHash))
                mod = LoadLibraryExW(dll.c_str(),nullptr,LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR|LOAD_LIBRARY_SEARCH_SYSTEM32);
        }
    }
    CloseHandle(f);
    return mod;
}

struct Asus {
    HMODULE mod = nullptr;
    using Read = int (WINAPI*)();
    using Shutdown = void (WINAPI*)();
    using Rpm = int (WINAPI*)(int);
    using Mode = int (WINAPI*)(BYTE);
    using Duty = int (WINAPI*)(int,BYTE);
    Read init{},count{},mode{},temp[3]{};
    Shutdown done{};
    Rpm rpm{};
    Mode test{};
    Duty pwm{};
    bool live = false;
    bool bind() {
        mod = loadLibraryChecked();
        if (!mod) return false;
        #define BIND(field,symbol) field = reinterpret_cast<decltype(field)>(GetProcAddress(mod,#symbol)); if (!field) return false
        BIND(init,InitializeWinIo);
        BIND(done,ShutdownWinIo);
        BIND(count,HealthyTable_FanCounts);
        BIND(mode,HealthyTable_GetFanTestMode);
        BIND(rpm,ProArt_Read_Fan);
        temp[0]=reinterpret_cast<Read>(GetProcAddress(mod,"ProArt_Read_Cpu_Temperature"));
        temp[1]=reinterpret_cast<Read>(GetProcAddress(mod,"HealthyTable_Read_Cpu_Temperature"));
        temp[2]=reinterpret_cast<Read>(GetProcAddress(mod,"Thermal_Read_Cpu_Temperature"));
        BIND(test,HealthyTable_SetFanTestMode);
        BIND(pwm,Set_FanPwmDuty);
        #undef BIND
        return true;
    }
    ~Asus() { if (live) done(); if (mod) FreeLibrary(mod); }
};

// One atomic, volatile snapshot. HKLM is read-only to the standard UI process.
enum Phase { Idle, Checking, Ready, Starting, Running, Restoring, Restored, Failed, Monitoring };
enum Error { Ok, WrongModel, LibraryChanged, InitFailed, CountMismatch, ModeBusy,
             BadReading, ModeNotSet, PwmFailed, NoRamp, LostMode, ResetUnconfirmed,
             NoPulse, InvalidCommand, NoStatus, InternalError, RecoveryNeeded,
             BadCpuTemp, BadGpuTemp, WeakFeedback, TooHot };
struct Snapshot {
    int version=1, pid=static_cast<int>(GetCurrentProcessId()), phase=Idle, error=Ok;
    int count=-1, mode=-1, cpu=-1, gpu=-1, peakCpu=0, peakGpu=0, remaining=0;
    int initialCpu=-1, initialGpu=-1, init=-1, lastError=0, modeReturn=-1, pwm0=-1, pwm1=-1, resetReturn=-1;
};
static_assert(sizeof(Snapshot)==19*4);
static Snapshot snap;
static HKEY key=nullptr;
static HANDLE cancelEvent=nullptr;
static HANDLE restoredEvent=nullptr;
static SERVICE_STATUS_HANDLE scmStatus=nullptr;
static volatile LONG64 lastPulse=0;
static bool publish(Phase state) {
    snap.phase=state;
    return key && RegSetValueExW(key,L"State",0,REG_BINARY,reinterpret_cast<const BYTE*>(&snap),sizeof(snap)) == ERROR_SUCCESS;
}
static bool cancelRequested(DWORD delay=0) { return WaitForSingleObject(cancelEvent,delay)!=WAIT_TIMEOUT; }
static bool pulseFresh() {
    const auto pulse = InterlockedCompareExchange64(&lastPulse,0,0);
    return pulse && GetTickCount64()-static_cast<ULONGLONG>(pulse) < 5500;
}
// A separate reading keeps the existing fan snapshot ABI. Never substitute a
// thermal zone or reuse stale samples when this model returns an invalid value.
struct CpuReading {
    ULONGLONG tick;
    int value, source;
};
static_assert(sizeof(CpuReading)==16);
static CpuReading readCpu(Asus& fw) {
    for (int i=0;i<3;i++) {
        if (!fw.temp[i]) continue;
        const int value=fw.temp[i]();
        if (value>0 && value<125) return {GetTickCount64(),value,i+1};
    }
    return {GetTickCount64(),-1,0};
}
static void publishReading(const CpuReading& reading) {
    RegSetValueExW(key,L"CpuReading",0,REG_BINARY,reinterpret_cast<const BYTE*>(&reading),sizeof(reading));
}
static void publishCpu(Asus& fw) { publishReading(readCpu(fw)); }
static Error monitor(Asus& fw) {
    if (!publish(Monitoring)) return NoStatus;
    for (int i=0;i<50 && !pulseFresh();i++) if (cancelRequested(100)) return Ok;
    while (pulseFresh() && !cancelRequested()) {
        publishCpu(fw);
        if (cancelRequested(1600)) break;
    }
    return Ok;
}
static bool sample(Asus& fw) {
    snap.cpu=fw.rpm(0);
    snap.gpu=fw.rpm(1);
    if (snap.cpu<0 || snap.cpu>7500 || snap.gpu<0 || snap.gpu>7500) return false;
    snap.peakCpu=std::max(snap.peakCpu,snap.cpu);
    snap.peakGpu=std::max(snap.peakGpu,snap.gpu);
    return true;
}

static bool owned() {
    DWORD v=0, cb=sizeof(v);
    return RegGetValueW(key,nullptr,L"Owned",RRF_RT_REG_DWORD,nullptr,&v,&cb)==ERROR_SUCCESS && v==1;
}
static bool markOwned(DWORD flag) {
    return RegSetValueExW(key,L"Owned",0,REG_DWORD,reinterpret_cast<const BYTE*>(&flag),sizeof(flag))==ERROR_SUCCESS;
}
// Exit the global test mode. Never send a zero fan duty. The return
// value alone cannot prove a successful reset, so re-read the mode.
static bool restore(Asus& fw) {
    snap.remaining=0;
    publish(Restoring);
    for (int attempt=0;attempt<5;attempt++) {
        snap.resetReturn=fw.test(0);
        Sleep(100);
        snap.mode=fw.mode();
        if (snap.mode==0 && snap.resetReturn==1) {
            if (!markOwned(0)) return false;
            SetEvent(restoredEvent);
            return true;
        }
        Sleep(160);
    }
    return false;
}

// Keep the two fan writes adjacent and require both acknowledgements.
static Error drive(Asus& fw,int percent,int& sent) {
    if (percent<StartRamp::floor || percent>100) return WeakFeedback;
    if (percent==sent) return Ok;
    const BYTE value=static_cast<BYTE>(Curve::pwm(percent));
    snap.pwm0=fw.pwm(0,value);
    snap.pwm1=fw.pwm(1,value);
    if (snap.pwm0!=1 || snap.pwm1!=1) return PwmFailed;
    sent=percent;
    return Ok;
}
static bool lostModeFlag(Asus& fw,bool& seen) {
    snap.mode=fw.mode();
    if (snap.mode<0 || snap.mode>=255 || (seen && !snap.mode)) return true;
    seen|=snap.mode!=0;
    return false;
}
static Error runFull(Asus& fw,int seconds,int (*gpu)()) {
    snap.remaining=seconds;
    if (!publish(Starting)) return NoStatus;
    auto cpu=readCpu(fw);
    publishReading(cpu);
    if (cancelRequested()) return Ok;
    if (!pulseFresh()) return NoPulse;
    snap.modeReturn=fw.test(1);
    if (snap.modeReturn!=1) return ModeNotSet;
    const auto start=GetTickCount64(),deadline=start+seconds*1000ULL;
    bool activeFlagSeen=false,speedSeen=false;
    StartRamp ramp;
    int sent=0;
    ULONGLONG readAt=start+400,checkAt=start+700;
    while (!cancelRequested()) {
        auto tick=GetTickCount64();
        if (tick>=deadline) break;
        if (!pulseFresh()) return NoPulse;
        if (tick>=readAt) {
            cpu=readCpu(fw);
            publishReading(cpu);
            readAt=tick+(sent==100 ? 1000 : 400);
        }
        const int gpuC=gpu();
        // A maximum request is not temperature controlled. If the sensors
        // cannot establish that a gentle start is safe, skip it completely.
        const bool fast=sent==100 || cpu.value<1 || cpu.value>=90 || gpuC<1 || gpuC>=80;
        tick=GetTickCount64();
        if (tick>=deadline || cancelRequested()) break;
        if (!pulseFresh()) return NoPulse;
        int pct=fast ? 100 : ramp.at(100,snap.initialCpu,snap.initialGpu,tick-start);
        if (cpu.value>=75 || gpuC>=70) pct=std::max(pct,60);
        if (auto e=drive(fw,std::max(sent,pct),sent);e!=Ok) return e;
        if (tick>=checkAt) {
            if (tick-start>=4000 && lostModeFlag(fw,activeFlagSeen)) return LostMode;
            if (!sample(fw)) return BadReading;
            const auto elapsed=GetTickCount64()-start;
            const bool bothFast=snap.cpu>=3000 && snap.gpu>=3000;
            if (elapsed>=4000 && bothFast) speedSeen=true;
            if ((elapsed>=7000 || speedSeen) && !bothFast) return NoRamp;
            checkAt=tick+850;
        }
        tick=GetTickCount64();
        if (tick>=deadline) break;
        snap.remaining=static_cast<int>((deadline-tick+999)/1000);
        if (!publish(Running)) return NoStatus;
        auto next=std::min({readAt,checkAt,deadline,start+((tick-start)/1000+1)*1000});
        if (sent!=100) next=std::min(next,tick+170);
        if (next>tick && cancelRequested(static_cast<DWORD>(next-tick))) break;
    }
    return Ok;
}

// Never block the fan watchdog waiting on a driver for a GPU temperature.
// The worker has no access to the fan interface. This worker only reports temperature.
static volatile LONG64 gpuStamp=0;
static HANDLE gpuStop=nullptr;
static DWORD WINAPI gpuReader(void*) {
    using Init=int(WINAPI*)();
    using Handle=int(WINAPI*)(unsigned,void**);
    using Temp=int(WINAPI*)(void*,unsigned,unsigned*);
    HMODULE m=LoadLibraryExW(L"nvml.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!m) return 1;
    const auto init=reinterpret_cast<Init>(GetProcAddress(m,"nvmlInit_v2"));
    const auto done=reinterpret_cast<Init>(GetProcAddress(m,"nvmlShutdown"));
    const auto get=reinterpret_cast<Handle>(GetProcAddress(m,"nvmlDeviceGetHandleByIndex_v2"));
    const auto temp=reinterpret_cast<Temp>(GetProcAddress(m,"nvmlDeviceGetTemperature"));
    if (init && done && get && temp && init()==0) {
        void* dev=nullptr;
        if (get(0,&dev)==0 && dev) {
            do {
                unsigned value=0;
                if (temp(dev,0,&value)!=0 || value<1 || value>=125) {
                    InterlockedExchange64(&gpuStamp,0);
                    break;
                }
                InterlockedExchange64(&gpuStamp,static_cast<LONG64>((GetTickCount64()<<8)|value));
            } while (WaitForSingleObject(gpuStop,400)==WAIT_TIMEOUT);
        }
        done();
    }
    FreeLibrary(m);
    return 0;
}
static int gpuValue() {
    const auto packet=static_cast<ULONGLONG>(InterlockedCompareExchange64(&gpuStamp,0,0));
    return packet && GetTickCount64()-(packet>>8)<3000 ? int(packet&255) : -1;
}
struct GpuSession {
    HANDLE worker=nullptr;
    bool open() {
        gpuStop=CreateEventW(nullptr,TRUE,FALSE,nullptr);
        if (!gpuStop) return false;
        worker=CreateThread(nullptr,0,gpuReader,nullptr,0,nullptr);
        if (!worker) return false;
        for (int i=0;i<32 && !cancelRequested();i++) {
            if (WaitForSingleObject(worker,90)!=WAIT_TIMEOUT) return false;
            if (gpuValue()>0) return true;
        }
        return false;
    }
    ~GpuSession() {
        if (!gpuStop) return;
        SetEvent(gpuStop);
        // Cleanup runs after fan release. This is a single-use service process.
        if (!worker || WaitForSingleObject(worker,600)==WAIT_OBJECT_0) CloseHandle(gpuStop);
        if (worker) CloseHandle(worker);
    }
};
struct CurveState {
    ULONGLONG tick;
    int pid,cpu,gpu,requested,applied,guard;
};
static_assert(sizeof(CurveState)==32);
static Error temperatures(Asus& fw,int (*gpu)(),int& cpuC,int& gpuC) {
    auto reading=readCpu(fw);
    publishReading(reading);
    cpuC=reading.value;
    gpuC=gpu();
    if (cpuC<1 || cpuC>=125) return BadCpuTemp;
    if (gpuC<1 || gpuC>=125) return BadGpuTemp;
    // 100 C requests full output. A brief 101 C reading must not cancel it.
    // This is an application handoff only; hardware thermal limits are untouched.
    if (cpuC>=102 || gpuC>=88) return TooHot;
    return Ok;
}
static Error runCurve(Asus& fw,const Curve& curve,int (*gpu)()) {
    snap.remaining=0; // countdown is reserved for explicit max presets
    int cpuC=0,gpuC=0;
    Error e=temperatures(fw,gpu,cpuC,gpuC);
    if (e!=Ok) return e;
    if (!publish(Starting)) return NoStatus;
    if (cancelRequested()) return Ok;
    if (!pulseFresh()) return NoPulse;
    Regulator regulator;
    snap.modeReturn=fw.test(1);
    if (snap.modeReturn!=1) return ModeNotSet;
    const auto start=GetTickCount64();
    int sent=0;
    bool seen=false;
    ULONGLONG sampleAt=start+700,modeAt=start+1150;
    while (!cancelRequested()) {
        if (!pulseFresh()) return NoPulse;
        const auto cycle=GetTickCount64();
        if (sent) {
            // Spread tachometer/mode reads out. Measure from cycle start so
            // slow hardware calls consume, rather than extend, the wait.
            if (cycle>=sampleAt) {
                if (!sample(fw)) return BadReading;
                sampleAt=cycle+950;
            }
            if (cycle>=modeAt) {
                if (lostModeFlag(fw,seen)) return LostMode;
                modeAt=cycle+1000;
            }
            e=temperatures(fw,gpu,cpuC,gpuC);
            if (e!=Ok) return e;
        }
        const auto elapsed=GetTickCount64()-start;
        if (cancelRequested()) break;
        if (!pulseFresh()) return NoPulse;
        const int target=curve.demand(cpuC,gpuC);
        const bool urgent=cpuC>=100 || gpuC>=85;
        int pct=regulator.step(target,snap.cpu,snap.gpu,elapsed,urgent,cpuC>=90 || gpuC>=80);
        if (pct<StartRamp::floor || (elapsed>=StartRamp::duration && pct<60)) return WeakFeedback;
        if (pct<60 && (cpuC>=75 || gpuC>=70 || sent>=60)) pct=regulator.applied=60;
        if (auto err=drive(fw,pct,sent);err!=Ok) return err;
        const CurveState state{GetTickCount64(),snap.pid,cpuC,gpuC,target,sent,regulator.guard?1:0};
        if (RegSetValueExW(key,L"CurveState",0,REG_BINARY,reinterpret_cast<const BYTE*>(&state),sizeof(state))!=ERROR_SUCCESS)
            return NoStatus;
        if (!publish(Running)) return NoStatus;
        const auto next=cycle+(regulator.starting ? 230 : 420);
        const auto now=GetTickCount64();
        if (cancelRequested(static_cast<DWORD>(next>now ? next-now : 25))) break;
    }
    return Ok;
}

static Error runOwned(Asus& fw,const Curve& curve,int seconds,int (*gpu)()) {
    Error err=InternalError;
    try { err=seconds ? runFull(fw,seconds,gpu) : runCurve(fw,curve,gpu); } catch (...) { err=InternalError; }
    if ((err==ModeNotSet && snap.modeReturn==0) ||
        (snap.modeReturn==-1 && err!=ModeNotSet && err!=InternalError)) {
        if (!markOwned(0)) return ResetUnconfirmed;
        return err;
    }
    if (!restore(fw)) return ResetUnconfirmed;
    return err;
}

static Error execute(const wchar_t* verb) {
    Curve curve;
    int seconds=0;
    if (!wcscmp(verb,L"max15")) seconds=15;
    else if (!wcscmp(verb,L"max60")) seconds=60;
    else if (!wcscmp(verb,L"max300")) seconds=300;
    const bool tracking=Curve::parse(verb,curve);
    const bool reset=!wcscmp(verb,L"auto");
    const bool rescue=!wcscmp(verb,L"recover");
    const bool temperature=!wcscmp(verb,L"monitor");
    if (!seconds && !tracking && !reset && !rescue && !temperature && wcscmp(verb,L"probe")) return InvalidCommand;
    if (rescue && !owned()) return Ok;
    if (!targetModel()) return WrongModel;
    Asus fw;
    if (!fw.bind()) return LibraryChanged;
    SetLastError(0);
    snap.init=fw.init();
    snap.lastError=static_cast<int>(GetLastError());
    if (snap.init!=1) return InitFailed;
    fw.live=true;
    // The monitor path exits here, before any fan commands or recovery.
    if (temperature) return owned() ? RecoveryNeeded : monitor(fw);
    snap.count=fw.count();
    if (snap.count!=2) return CountMismatch;
    snap.mode=fw.mode();
    if (reset || rescue) {
        if (!owned()) return snap.mode==0 ? Ok : ModeBusy;
        return restore(fw) ? Ok : ResetUnconfirmed;
    }
    if (owned()) return RecoveryNeeded;
    if (snap.mode!=0) return ModeBusy;
    if (!seconds && !tracking) return sample(fw) ? Ok : BadReading;
    // A control command also requires a live UI. Stop/timeout before acquiring
    // ownership is a no-op, including if the caller dies during startup.
    if (!publish(Ready)) return NoStatus;
    for (int i=0;i<50 && !pulseFresh();i++) if (cancelRequested(100)) return Ok;
    if (!pulseFresh()) return NoPulse;
    if (cancelRequested()) return Ok;
    GpuSession gpuSession;
    const bool gpuReady=gpuSession.open();
    if (tracking) {
        if (!gpuReady) return cancelRequested() ? Ok : BadGpuTemp;
        int c=0,g=0;
        const Error failed=temperatures(fw,gpuValue,c,g);
        if (failed!=Ok) return failed;
    }
    // Heartbeat and NVML startup can take several seconds. Sample near handoff.
    if (!sample(fw)) return BadReading;
    snap.initialCpu=snap.cpu;
    snap.initialGpu=snap.gpu;
    if (fw.mode()!=0) return ModeBusy;
    if (cancelRequested()) return Ok;
    if (!pulseFresh()) return NoPulse;
    if (!markOwned(1)) return NoStatus;
    RegDeleteValueW(key,L"ActiveMode");
    return runOwned(fw,curve,seconds,gpuValue);
}
static DWORD WINAPI control(DWORD code,DWORD eventType,LPVOID,LPVOID) {
    if (code==128) {
        InterlockedExchange64(&lastPulse,static_cast<LONG64>(GetTickCount64()));
        return NO_ERROR;
    }
    if (code==SERVICE_CONTROL_STOP || code==SERVICE_CONTROL_SHUTDOWN ||
        (code==SERVICE_CONTROL_POWEREVENT && (eventType==PBT_APMSUSPEND ||
          eventType==PBT_APMRESUMEAUTOMATIC || eventType==PBT_APMRESUMESUSPEND)) ||
        (code==SERVICE_CONTROL_SESSIONCHANGE && (eventType==WTS_SESSION_LOCK || eventType==WTS_SESSION_LOGOFF))) {
        SetEvent(cancelEvent);
        if (code==SERVICE_CONTROL_POWEREVENT || code==SERVICE_CONTROL_SHUTDOWN)
            WaitForSingleObject(restoredEvent,2000);
        return NO_ERROR;
    }
    return (code==SERVICE_CONTROL_INTERROGATE || code==SERVICE_CONTROL_POWEREVENT ||
            code==SERVICE_CONTROL_SESSIONCHANGE) ? NO_ERROR : ERROR_CALL_NOT_IMPLEMENTED;
}
static void setStatus(DWORD state,DWORD code=0) {
    SERVICE_STATUS status{};
    status.dwServiceType=SERVICE_WIN32_OWN_PROCESS;
    status.dwCurrentState=state;
    if (state==SERVICE_RUNNING)
        status.dwControlsAccepted=SERVICE_ACCEPT_STOP|SERVICE_ACCEPT_SHUTDOWN|SERVICE_ACCEPT_POWEREVENT|SERVICE_ACCEPT_SESSIONCHANGE;
    status.dwWin32ExitCode=code;
    SetServiceStatus(scmStatus,&status);
}
static void WINAPI serviceMain(DWORD argc,LPWSTR* argv) {
    cancelEvent=CreateEventW(nullptr,TRUE,FALSE,nullptr);
    restoredEvent=CreateEventW(nullptr,TRUE,FALSE,nullptr);
    scmStatus=RegisterServiceCtrlHandlerExW(serviceName,control,nullptr);
    if (!scmStatus) return;
    if (!cancelEvent || !restoredEvent ||
        RegCreateKeyExW(HKEY_LOCAL_MACHINE,resultKey,0,nullptr,REG_OPTION_VOLATILE,
                         KEY_SET_VALUE|KEY_QUERY_VALUE,nullptr,&key,nullptr)!=ERROR_SUCCESS || !publish(Checking)) {
        setStatus(SERVICE_STOPPED,ERROR_NOT_READY);
        return;
    }
    setStatus(SERVICE_RUNNING);
    try {
        snap.error=execute(argc==2 ? argv[1] : argc==1 ? L"recover" : L"invalid");
    } catch (...) { snap.error=InternalError; }
    SetEvent(restoredEvent);
    publish(snap.error ? Failed : (argc==2 && !wcscmp(argv[1],L"probe") ? Ready : Restored));
    RegCloseKey(key);
    setStatus(SERVICE_STOPPED);
}

struct ScHandle {
    SC_HANDLE h;
    ~ScHandle() { if (h) CloseServiceHandle(h); }
    operator SC_HANDLE() const { return h; }
};
static DWORD grantOperator(SC_HANDLE service) {
    // Only this user can request a timed preset, stop, heartbeat and query.
    // Never grant CHANGE_CONFIG, WRITE_DAC, or arbitrary file access.
    HANDLE token=nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return GetLastError();
    alignas(TOKEN_USER) BYTE data[sizeof(TOKEN_USER)+SECURITY_MAX_SID_SIZE]{};
    DWORD size=0;
    BOOL ok=GetTokenInformation(token, TokenUser, data, sizeof(data), &size);
    DWORD err=ok ? 0 : GetLastError();
    CloseHandle(token);
    if (!ok) return err;
    wchar_t* sid=nullptr;
    if (!ConvertSidToStringSidW(reinterpret_cast<TOKEN_USER*>(data)->User.Sid,&sid)) return GetLastError();
    wstring acl=wstring(L"D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;0x00000134;;;")+sid+L")";
    LocalFree(sid);
    PSECURITY_DESCRIPTOR sd=nullptr;
    if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(acl.c_str(),SDDL_REVISION_1,&sd,nullptr)) return GetLastError();
    err=SetServiceObjectSecurity(service,DACL_SECURITY_INFORMATION,sd) ? 0 : GetLastError();
    LocalFree(sd);
    return err;
}
static DWORD setup(bool remove) {
    PWSTR root=nullptr;
    if (FAILED(SHGetKnownFolderPath(FOLDERID_ProgramFilesX64,0,nullptr,&root))) return ERROR_PATH_NOT_FOUND;
    const wstring dir=wstring(root)+L"\\GHelperNUC14Fan";
    LocalFree(root);
    const wstring exe=dir+L"\\NucFan.exe";
    const wstring command=L"\""+exe+L"\" --service";
    ScHandle manager{OpenSCManagerW(nullptr,nullptr,SC_MANAGER_CONNECT|SC_MANAGER_CREATE_SERVICE)};
    if (!manager.h) return GetLastError();
    ScHandle service{OpenServiceW(manager,serviceName,SERVICE_ALL_ACCESS)};
    if (!service.h && GetLastError()!=ERROR_SERVICE_DOES_NOT_EXIST) return GetLastError();
    if (service.h) {
        alignas(QUERY_SERVICE_CONFIGW) BYTE buf[8192]{};
        auto cfg=reinterpret_cast<QUERY_SERVICE_CONFIGW*>(buf);
        DWORD cb=0;
        if (!QueryServiceConfigW(service,cfg,sizeof(buf),&cb)) return GetLastError();
        if (_wcsicmp(cfg->lpBinaryPathName,command.c_str()) || cfg->dwStartType!=SERVICE_DEMAND_START)
            return ERROR_INVALID_SERVICE_ACCOUNT;
        SERVICE_STATUS state{};
        if (!QueryServiceStatus(service,&state)) return GetLastError();
        if (state.dwCurrentState!=SERVICE_STOPPED) return ERROR_SERVICE_ALREADY_RUNNING;
        if (GetFileAttributesW(dir.c_str()) & FILE_ATTRIBUTE_REPARSE_POINT) return ERROR_BAD_PATHNAME;
    }
    DWORD pending=0,pendingBytes=sizeof(pending);
    if (RegGetValueW(HKEY_LOCAL_MACHINE,resultKey,L"Owned",RRF_RT_REG_DWORD,nullptr,&pending,&pendingBytes)==ERROR_SUCCESS && pending)
        return ERROR_BUSY;
    if (remove) {
        if (!service.h) return ERROR_SERVICE_DOES_NOT_EXIST;
        if (!DeleteService(service)) return GetLastError();
        RegDeleteKeyW(HKEY_LOCAL_MACHINE,resultKey);
        if (!DeleteFileW(exe.c_str()) && GetLastError()!=ERROR_FILE_NOT_FOUND) return GetLastError();
        RemoveDirectoryW(dir.c_str()); // empty only
        return 0;
    }
    if (!targetModel()) return ERROR_NOT_SUPPORTED;
    { Asus check; if (!check.bind()) return ERROR_REVISION_MISMATCH; }
    wchar_t self[32768];
    const DWORD len=GetModuleFileNameW(nullptr,self,_countof(self));
    if (!len || len>=_countof(self)) return ERROR_BAD_PATHNAME;
    // Program Files inherits the system ACL. Never place a service in a
    // user-writable checkout or use a configurable service binary path.
    const bool fresh=!service.h;
    if (fresh && !CreateDirectoryW(dir.c_str(),nullptr)) return GetLastError();
    const wstring staging=dir+L"\\NucFan.new";
    if (!CopyFileW(self,staging.c_str(),TRUE)) {
        DWORD e=GetLastError(); if (fresh) RemoveDirectoryW(dir.c_str()); return e;
    }
    // CopyFile may preserve the source DACL. Reset it to the protected parent.
    PSECURITY_DESCRIPTOR sd=nullptr;
    bool aclOK=ConvertStringSecurityDescriptorToSecurityDescriptorW(
        L"D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;BU)",SDDL_REVISION_1,&sd,nullptr) &&
        SetFileSecurityW(staging.c_str(),DACL_SECURITY_INFORMATION|PROTECTED_DACL_SECURITY_INFORMATION,sd);
    DWORD err=aclOK ? 0 : GetLastError();
    if (sd) LocalFree(sd);
    if (err || !MoveFileExW(staging.c_str(),exe.c_str(),fresh ? MOVEFILE_WRITE_THROUGH : MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH)) {
        if (!err) err=GetLastError();
        DeleteFileW(staging.c_str()); if (fresh) RemoveDirectoryW(dir.c_str()); return err;
    }
    if (fresh) {
        service.h=CreateServiceW(manager,serviceName,displayName,SERVICE_ALL_ACCESS,
            SERVICE_WIN32_OWN_PROCESS,SERVICE_DEMAND_START,SERVICE_ERROR_NORMAL,command.c_str(),
            nullptr,nullptr,nullptr,nullptr,nullptr);
        if (!service.h) err=GetLastError();
    }
    if (!err && !fresh && !ChangeServiceConfigW(service,SERVICE_NO_CHANGE,SERVICE_NO_CHANGE,SERVICE_NO_CHANGE,
            nullptr,nullptr,nullptr,nullptr,nullptr,nullptr,displayName)) err=GetLastError();
    if (!err) err=grantOperator(service);
    if (!err) {
        wchar_t desc[]=L"NUC14SRK Fan Control • 按需读取温度、限时满转或持续曲线调速。手动停止、异常或断开时恢复自动。";
        SERVICE_DESCRIPTIONW info{desc};
        ChangeServiceConfig2W(service,SERVICE_CONFIG_DESCRIPTION,&info);
        // On an unexpected service crash SCM gets one chance to release our
        // own override. A restart with no arguments can never start a boost.
        SC_ACTION actions[]={{SC_ACTION_RESTART,1500},{SC_ACTION_NONE,0}};
        SERVICE_FAILURE_ACTIONSW recovery{60,nullptr,nullptr,2,actions};
        if (!ChangeServiceConfig2W(service,SERVICE_CONFIG_FAILURE_ACTIONS,&recovery)) err=GetLastError();
    }
    if (err && fresh) {
        if (service.h) DeleteService(service);
        DeleteFileW(exe.c_str());
        RemoveDirectoryW(dir.c_str());
    }
    return err;
}

int WINAPI wWinMain(HINSTANCE,HINSTANCE,PWSTR args,int) {
    SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!wcscmp(args,L"--service")) {
        SERVICE_TABLE_ENTRYW table[]={{serviceName,serviceMain},{nullptr,nullptr}};
        return StartServiceCtrlDispatcherW(table) ? 0 : static_cast<int>(GetLastError());
    }
    if (!wcscmp(args,L"--check")) {
        if (!targetModel()) return WrongModel;
        Asus fw;
        return fw.bind() ? 0 : LibraryChanged;
    }
    if (!wcscmp(args,L"--install")) return static_cast<int>(setup(false));
    if (!wcscmp(args,L"--remove")) return static_cast<int>(setup(true));
    MessageBoxW(nullptr,L"请从 NUC14SRK Fan Control 面板使用此组件。\nLaunch NUC14SRK-FanControl.exe to open the panel.",displayName,MB_OK|MB_ICONINFORMATION);
    return ERROR_INVALID_PARAMETER;
}
