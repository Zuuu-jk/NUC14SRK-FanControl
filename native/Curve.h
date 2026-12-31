// NUC14SRK Fan Control, GPL-3.0-or-later.
// Piecewise-linear PWM requests, not a claim of linear RPM.
#pragma once
struct Curve {
    static constexpr int count=6;
    int points[count]{};
    static constexpr int degrees[count]={40,55,65,75,85,100};

    static bool parse(const wchar_t* text, Curve& out) {
        // Incompatible with the old timed format on purpose. A stale client
        // expecting a timeout must never accidentally start an open-ended run.
        if (!text || wcsncmp(text,L"track:",6)) return false;
        const wchar_t* p=text+6;
        int v[count]{};
        for (int k=0;k<count;k++) {
            int n=0;
            if (*p<L'1' || *p>L'9') return false;
            while (*p>=L'0' && *p<=L'9') {
                n=n*10+int(*p++-L'0');
                if (n>100) return false;
            }
            if (k+1<count && *p++!=L':') return false;
            v[k]=n;
        }
        if (*p || v[0]<60 || v[3]<80 || v[4]<90 || v[5]!=100) return false;
        for (int k=1;k<count;k++) if (v[k]<v[k-1]) return false;
        for (int k=0;k<count;k++) out.points[k]=v[k];
        return true;
    }
    int target(int hot) const {
        if (hot<=degrees[0]) return points[0];
        for (int k=1;k<count;k++) {
            int span=degrees[k]-degrees[k-1];
            // Do not round the last CPU segment up to 100% at 99 C.
            int rounding=(k==count-1)?0:span/2;
            if (hot<=degrees[k])
                return points[k-1]+((points[k]-points[k-1])*(hot-degrees[k-1])+rounding)/span;
        }
        return 100;
    }
    int demand(int cpu,int gpu) const {
        // Keep the GPU's original 75..85 C ramp independent of the CPU extension.
        int gpuTarget=gpu>=85 ? 100 : gpu<=75 ? target(gpu) :
            points[3]+((100-points[3])*(gpu-75)+5)/10;
        return std::max(target(cpu),gpuTarget);
    }
    static int pwm(int percent) {return (percent*255+50)/100;}
};

// Starting point only. The fans have different tachometers but share a duty.
// Use the faster fan and a conservative estimate, never treat RPM as % PWM.
struct StartRamp {
    static constexpr int floor=35;
    static constexpr ULONGLONG duration=2500;
    int first=0;
    int at(int target,int cpuRpm,int gpuRpm,ULONGLONG ms) {
        if (!first) {
            const int rpm=std::max(cpuRpm,gpuRpm);
            first=std::clamp((rpm+39)/40,floor,target);
        }
        if (ms>=duration || first>=target) return target;
        const double t=double(ms)/duration;
        const double f=t*t*(3.0-2.0*t);
        return first+static_cast<int>((target-first)*f+0.5);
    }
};

struct Regulator {
    StartRamp ramp;
    bool starting=true,guard=false;
    int applied=0,goal=0;
    double average=0;
    ULONGLONG lastSample=0,lastMove=0,highSince=0,lowSince=0,weakSince=0,guardSince=0;

    // Return 0 to release, never to send zero duty. Inputs are fresh readings,
    // not the number of UI ticks. Emergency decisions use the raw temperatures.
    int step(int request,int cpuRpm,int gpuRpm,ULONGLONG ms,bool urgent=false,bool warm=false) {
        if (request<60 || request>100 || cpuRpm<0 || gpuRpm<0) return 0;
        const int rpm=std::min(cpuRpm,gpuRpm);
        if (applied && ms>=3500 && rpm<900) return 0;
        if (guard) return ms-guardSince>=3200 ? 0 : 100;
        // Changing the duty must not keep restarting the stall timeout.
        const int minimum=applied==100 ? 3000 : applied>=80 ? 1900 : 1400;
        if (applied && rpm<minimum) {
            if (!weakSince) weakSince=ms;
            if (ms>=4000 && ms-weakSince>=3200) {
                if (applied==100) return 0;
                guard=true; guardSince=ms;
                return applied=100;
            }
        } else weakSince=0;

        const auto dt=ms-lastSample;
        lastSample=ms;
        if (!applied) {goal=request; average=request;}
        // One hot reading must not cause a sustained high command. Weight by
        // elapsed time because ASUS driver calls have variable latency.
        average+=(request-average)*double(dt)/(850.0+dt);
        if (urgent || warm) {
            starting=false;
            highSince=0;
            if (urgent || request>=applied) {
                goal=applied=urgent ? 100 : request;
                average=goal; lowSince=0; lastMove=ms;
                return applied;
            }
        }
        if (request<=goal) {
            highSince=0;
            goal=request; // cancel the rest of an upward move on a cool sample
        } else {
            if (!highSince) highSince=ms;
            if (ms-highSince>=850) goal=std::min(request,static_cast<int>(average+0.5));
        }
        if (starting) {
            const int next=ramp.at(goal,cpuRpm,gpuRpm,ms);
            if (ms>=StartRamp::duration || next>=goal) starting=false;
            if (next>=applied) { lastMove=ms; return applied=next; }
        }
        if (goal>applied && (goal-applied>=2 || goal==100 || applied<60)) {
            lowSince=0;
            if (ms-lastMove>=200) {
                int budget=static_cast<int>(std::min(6ULL,(ms-lastMove)*10/1000));
                applied=std::min(goal,applied+budget);
                lastMove=ms;
            }
        } else if (request<=applied-3 || (request==60 && applied>60)) {
            if (!lowSince) lowSince=ms;
            if (ms-lowSince>=1900 && ms-lastMove>=650) {
                const int budget=static_cast<int>(std::min(5ULL,(ms-lastMove)*4/1000));
                applied=std::max(request,applied-budget);
                lastMove=ms;
            }
        } else lowSince=0;
        return applied;
    }
};
