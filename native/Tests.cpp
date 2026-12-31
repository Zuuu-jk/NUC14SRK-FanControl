// Deterministic bench with no driver, registry or fan access.
#define UNICODE
#define _UNICODE
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define _WIN32_WINNT 0x0A00
#include <windows.h>
#include <cassert>
#include <cstdio>
#include <cwchar>
#include <vector>
#ifdef NDEBUG
#error Fan simulations must be built with assertions enabled.
#endif
static ULONGLONG clockMs=0, stopAt=0, releaseAt=0;
static bool usePulse=true,failPublish=false,lostMode=false,ownedFlag=false;
static int calls=0,autoCalls=0,currentMode=0,badFan=-1,badRpm=0,resetFailures=0;
struct Command {ULONGLONG elapsed; int duty;};
static std::vector<Command> trace;
static constexpr ULONGLONG epoch=100;
static ULONGLONG fakeNow();
static DWORD fakeWait(HANDLE,DWORD);
static LSTATUS fakeWrite(HKEY,LPCWSTR name,DWORD,DWORD,const BYTE* data,DWORD bytes) {
    if (!wcscmp(name,L"Owned")) {
        assert(bytes==sizeof(DWORD));
        ownedFlag=*data!=0;
    }
    return failPublish && !wcscmp(name,L"State") && calls>0 ? ERROR_WRITE_FAULT : ERROR_SUCCESS;
}
#define GetTickCount64 fakeNow
#define WaitForSingleObject fakeWait
#define RegSetValueExW fakeWrite
#define Sleep(ms) (clockMs+=(ms))
#include "NucFan.cpp"
static ULONGLONG fakeNow() {return clockMs;}
static DWORD fakeWait(HANDLE,DWORD ms) {
    if (clockMs<stopAt) clockMs=std::min(stopAt,clockMs+ms);
    if(usePulse) lastPulse=clockMs;
    return clockMs>=stopAt?WAIT_OBJECT_0:WAIT_TIMEOUT;
}
static int WINAPI fakePwm(int fan,BYTE duty) {
    assert(currentMode==1 && fan==calls%2 && duty>=Curve::pwm(35));
    if (clockMs-epoch>=2600) assert(duty>=Curve::pwm(60));
    if (fan==0) trace.push_back({clockMs-epoch,duty});
    else assert(trace.back().duty==duty);
    ++calls;
    return fan==badFan?0:1;
}
static int WINAPI fakeTest(BYTE requested) {
    assert(requested<=1);
    if (!requested) {
        if (!autoCalls) releaseAt=clockMs;
        autoCalls++;
        if (autoCalls<=resetFailures) return 0;
    }
    currentMode=requested;
    return 1;
}
// Some NUC firmware reports zero even during a valid session.
static int WINAPI fakeMode() {return currentMode && lostMode && clockMs>=4800 ? -1 : 0;}
static int WINAPI missingTemp() {return INT_MAX;}
static int WINAPI normalTemp() {return 65;}
static int testCelsius=0;
static int WINAPI boundaryTemp() {return testCelsius;}
static int WINAPI crossLimit() {return clockMs>=3000 ? 102 : 101;}
static int WINAPI afterFiveMinutes() {return clockMs<330000 ? 65 : 100;}
static bool sawSpike=false;
static int WINAPI singleSpike() {
    if (!sawSpike && clockMs>=5000) {sawSpike=true;return 76;}
    return clockMs<5000 ? 65 : 60;
}
static int WINAPI sustainedHeat() {return clockMs>=5000 && clockMs<14000 ? 76 : 65;}
static int WINAPI hotWhileStarting() {return clockMs>=900 ? 100 : 65;}
static int hotGpu() {return 85;}
static int coolGpu() {return 44;}
static int missingGpu() {return -1;}
static int lostGpu() {return clockMs>=2100?-1:50;}
static int thermalLimit() {return 88;}
static int WINAPI fakeRpm(int fan) {
    if (fan && badRpm) return badRpm;
    // Synthetic tachometers only. This is not a PWM calibration.
    if (trace.empty()) return fan ? snap.initialGpu : snap.initialCpu;
    return trace.back().duty*(fan?4186:3864)/255;
}
static void resetSim() {
    clockMs=epoch;
    stopAt=1000000;
    releaseAt=0;
    usePulse=ownedFlag=true;
    failPublish=sawSpike=lostMode=false;
    trace.clear();
    calls=autoCalls=currentMode=badRpm=resetFailures=0;
    badFan=-1; snap=Snapshot{}; lastPulse=epoch;
    // execute() normally populates these from the pre-flight tachometers.
    snap.cpu=snap.initialCpu=1200;
    snap.gpu=snap.initialGpu=1300;
}
// Use the same handoff and error path as the real service. A failed reset
// must leave the ownership record intact for the recovery attempt.
static Error session(Asus& fw,const Curve& curve,int seconds=0,int (*gpu)()=coolGpu) {
    const Error result=runOwned(fw,curve,seconds,gpu);
    if (result==ResetUnconfirmed) assert(ownedFlag && autoCalls==5);
    else {
        assert(!ownedFlag && !currentMode && snap.remaining==0);
        if (calls) assert(autoCalls==resetFailures+1 && snap.resetReturn==1);
    }
    return result;
}
static void checkRamp(int target) {
    assert(trace.size()>=3 && calls==2*static_cast<int>(trace.size()));
    assert(trace.front().elapsed==0 && trace.front().duty<Curve::pwm(target));
    assert(trace.back().elapsed>=1200 && trace.back().elapsed<=4000);
    assert(trace.back().duty==Curve::pwm(target));
    for (size_t i=1;i<trace.size();++i) {
        assert(trace[i].duty>trace[i-1].duty);
        assert(trace[i].elapsed>trace[i-1].elapsed);
    }
}
int main() {
    Asus fw;
    fw.test=fakeTest; fw.mode=fakeMode; fw.pwm=fakePwm; fw.rpm=fakeRpm;
    fw.temp[0]=normalTemp;
    key=reinterpret_cast<HKEY>(1);
    restoredEvent=CreateEventW(nullptr,TRUE,FALSE,nullptr);
    Curve curve;
    // A timed command includes the ramp. Finish at the same wall-clock
    // deadline independently of how many intermediate writes it requires.
    for(int sec: {15,60,300}) {
        resetSim(); assert(session(fw,curve,sec)==Ok);
        checkRamp(100);
        assert(releaseAt==epoch+sec*1000ULL && snap.peakCpu==3864 && snap.peakGpu==4186);
    }
    resetSim(); stopAt=900;
    assert(session(fw,curve,15)==Ok && releaseAt==stopAt && trace.back().duty<255);
    resetSim(); usePulse=false; assert(session(fw,curve,300)==NoPulse && releaseAt<=6600);
    resetSim(); badFan=1; assert(session(fw,curve,60)==PwmFailed);
    resetSim(); badRpm=1100; assert(session(fw,curve,60)==NoRamp && releaseAt<8200);
    resetSim(); badRpm=-1; assert(session(fw,curve,60)==BadReading);
    resetSim(); lostMode=true; assert(session(fw,curve,60)==LostMode);
    resetSim(); failPublish=true; assert(session(fw,curve,60)==NoStatus);
    resetSim(); resetFailures=2; assert(session(fw,curve,15)==Ok && autoCalls==3);
    resetSim(); resetFailures=5; assert(session(fw,curve,15)==ResetUnconfirmed && autoCalls==5);
    // A hot or missing sensor bypasses the ramp for a direct maximum request.
    for (auto gpu:{hotGpu,missingGpu}) {
        resetSim(); assert(session(fw,curve,15,gpu)==Ok && trace.front().duty==255);
    }
    resetSim(); fw.temp[0]=boundaryTemp; testCelsius=90;
    assert(session(fw,curve,15)==Ok && trace.front().duty==255);
    resetSim(); fw.temp[0]=missingTemp;
    assert(session(fw,curve,15)==Ok && trace.front().duty==255);
    resetSim(); fw.temp[0]=missingTemp;
    assert(readCpu(fw).value==-1);
    fw.temp[1]=normalTemp;
    assert(readCpu(fw).value==65 && readCpu(fw).source==2);
    usePulse=false;
    assert(monitor(fw)==Ok && !calls && !autoCalls && clockMs<7200);
    resetSim(); stopAt=800;
    assert(monitor(fw)==Ok && !calls && !autoCalls && clockMs<1800);
    for (auto invalid:{L"track:59:65:75:90:95:100",L"track:60:61:79:79:95:100",
         L"track:61:60:75:90:95:100",L"track:60:65:75:90:95:99",
         L"track:1:60:65:75:90:95:100",L"track:60:65:75:90:95:100:0",L"track:060:65:75:90:95:100",
         L"track:60:65:75:90:95:",L"track:60:65:75:90:100",L"track:-5:65:75:90:95:100",
         L"track:60:65:75:90:95:100X",L"curve6:300:60:60:60:80:90:100",L"max60",
         L"curve:10:60:65:75:90:100",L"track:60:65:75:85:89:100"})
        assert(!Curve::parse(invalid,curve));
    assert(Curve::parse(L"track:60:65:75:90:95:100",curve));
    assert(curve.target(20)==60 && curve.target(60)==70 && curve.target(65)==75 &&
        curve.target(80)==93 && curve.target(85)==95 && curve.target(95)==98 &&
        curve.target(99)==99 && curve.target(100)==100 && curve.target(101)==100);
    assert(curve.demand(60,80)==95 && curve.demand(85,50)==95 && curve.demand(80,85)==100);
    for(int c=1;c<102;c++) for(int g=1;g<88;g++) {
        const int req=curve.demand(c,g);
        assert(req>=60 && req<=100 && req>=curve.demand(c-1,g) && req>=curve.demand(c,g-1));
        assert((req==100)==(c>=100 || g>=85));
    }
    assert(Curve::pwm(60)==153 && Curve::pwm(80)==204 && Curve::pwm(100)==255);
    // Initial speed influences the first write, up to the curve target.
    Regulator cold,warm;
    int firstCold=cold.step(75,0,0,0);
    int firstWarm=warm.step(75,2900,3100,0);
    assert(firstCold==35 && firstWarm>firstCold && firstWarm<=75);
    for (ULONGLONG t=200;t<=3200;t+=200) {
        const int next=cold.step(75,1600,1700,t);
        assert(next>=firstCold && next<=75 && (t<2600 || next>=60));
        firstCold=next;
    }
    assert(firstCold==75);
    assert(cold.step(100,3000,3100,3300,true)==100);
    assert(cold.step(60,3800,3900,3450)==100);
    assert(cold.step(60,3800,3900,3900)==100);
    int last=100;
    for (ULONGLONG t=4100;t<=32000;t+=400) {
        int next=cold.step(60,3600,3800,t);
        assert(next<=last && next>=60 && last-next<=5);
        last=next;
    }
    assert(last<=62);
    assert(cold.step(60,3900,-1,32500)==0);
    assert(Regulator{}.step(59,1500,1400,0)==0);
    assert(Regulator{}.step(101,1500,1400,0)==0);

    // PWM adjustments must not perpetually restart the weak-feedback timer.
    Regulator weak;
    assert(weak.step(75,3000,3100,0)==75);
    ULONGLONG guardAt=0;
    for (ULONGLONG ms=300;ms<=7000;ms+=300) {
        const int duty=weak.step(75+static_cast<int>(ms/300),3000,1200,ms);
        if (weak.guard) {assert(duty==100);guardAt=ms;break;}
    }
    assert(guardAt && weak.step(75,3800,3900,guardAt+3100)==100);
    assert(weak.step(75,3800,3900,guardAt+3200)==0);

    fw.temp[1]=boundaryTemp;
    for(int c:{85,95,99,100,101}) {
        resetSim(); testCelsius=c;stopAt=10000;
        assert(session(fw,curve)==Ok && trace.back().duty==Curve::pwm(curve.target(c)));
        if (c>=100) assert(trace.front().duty==255);
    }
    for(int c:{102,103,110}) {
        resetSim(); testCelsius=c;
        assert(session(fw,curve)==TooHot && !calls && !currentMode);
    }
    resetSim(); fw.temp[1]=crossLimit;
    assert(session(fw,curve)==TooHot && calls==2 && trace.front().duty==255 && releaseAt>=3000 && releaseAt<4000);
    resetSim(); fw.temp[1]=hotWhileStarting;stopAt=4300;
    assert(session(fw,curve)==Ok && trace.front().duty<255 && trace.back().duty==255);
    assert(trace.back().elapsed>=800 && trace.back().elapsed<1700);
    fw.temp[1]=normalTemp;
    resetSim(); stopAt=10000;
    assert(session(fw,curve)==Ok && releaseAt==stopAt);
    checkRamp(75);
    resetSim(); stopAt=10000;
    snap.cpu=snap.initialCpu=2900;
    snap.gpu=snap.initialGpu=3100;
    assert(session(fw,curve)==Ok && trace.front().duty==Curve::pwm(firstWarm) && trace.back().duty==Curve::pwm(75));
    resetSim(); stopAt=10000;
    assert(session(fw,curve,0,hotGpu)==Ok && calls==2 && trace.front().duty==255);
    resetSim(); assert(session(fw,curve,0,missingGpu)==BadGpuTemp && !calls);
    resetSim(); assert(session(fw,curve,0,thermalLimit)==TooHot && !calls);
    resetSim(); assert(session(fw,curve,0,lostGpu)==BadGpuTemp && calls);
    resetSim(); badFan=1; assert(session(fw,curve)==PwmFailed);
    resetSim(); badRpm=450; assert(session(fw,curve)==WeakFeedback && releaseAt<5000);
    resetSim(); badRpm=1200;
    assert(session(fw,curve)==WeakFeedback && trace.back().duty==255 && releaseAt<13000);
    assert(std::count_if(trace.begin(),trace.end(),[](Command c){return c.duty==255;})==1);
    resetSim(); stopAt=900;
    assert(session(fw,curve)==Ok && releaseAt==stopAt && trace.back().duty<Curve::pwm(75));
    resetSim(); usePulse=false; assert(session(fw,curve)==NoPulse && releaseAt<=6600);
    resetSim(); lostMode=true; assert(session(fw,curve)==LostMode);
    resetSim(); failPublish=true; assert(session(fw,curve)==NoStatus);
    resetSim(); fw.temp[1]=nullptr; assert(session(fw,curve)==BadCpuTemp && !calls);

    // A single 65 -> 76 -> 60 C sample must not leave the fans at 91%.
    resetSim(); fw.temp[0]=singleSpike; stopAt=16000;
    assert(session(fw,curve)==Ok && sawSpike);
    for (auto cmd:trace) assert(cmd.duty<=Curve::pwm(77));
    assert(trace.back().duty<=Curve::pwm(72));
    // Sustained 76 C must eventually get the requested cooling, then ease
    // back toward 75% once the temperature falls to 65 C again.
    resetSim(); fw.temp[0]=sustainedHeat; stopAt=30000;
    assert(session(fw,curve)==Ok);
    bool rose=false,intermediate=false;
    for (auto cmd:trace) {
        if (cmd.elapsed<4900 || cmd.elapsed>=13900) continue;
        if (cmd.duty>Curve::pwm(75) && cmd.duty<Curve::pwm(90)) intermediate=true;
        if (cmd.duty>=Curve::pwm(90)) rose=true;
    }
    assert(rose && intermediate && trace.back().duty<=Curve::pwm(77));

    // One continuous run. The emergency threshold must still be honored
    // immediately after five minutes and there must be no implicit timeout.
    resetSim(); fw.temp[0]=afterFiveMinutes; stopAt=86400100ULL;
    assert(session(fw,curve)==Ok && releaseAt==stopAt && autoCalls==1);
    assert(trace.back().duty==255 && trace.back().elapsed>=329900 && trace.back().elapsed<330900);
    resetSim(); fw.temp[0]=normalTemp; stopAt=3600100;
    assert(Curve::parse(L"track:60:60:60:80:90:100",curve));
    assert(session(fw,curve)==Ok && releaseAt==stopAt);
    checkRamp(60);
    CloseHandle(restoredEvent);
    puts("PASS: simulated ramps, thermal transients, 24h continuous control, 1h steady, manual stop, max 15/60/300s, 8787 temperature pairs, 102/88 C cutoffs, heartbeat and service recovery");
}
