// NUC14SRK Fan Control, GPL-3.0-or-later
using System.Runtime.InteropServices;
using NucFanControl.Fan;
using static NucFanControl.Ui;

namespace NucFanControl;

internal sealed class PanelWindow : Form
{
    readonly Tile silent=new("silent",""), balanced=new("balanced",""), turbo=new("turbo",""),
        boost=new("boost",""), duration=new("duration",""), curve=new("curve",""),
        startup=new("start",""), language=new("language",""), hide=new("close","");
    readonly NotifyIcon tray=new();
    readonly Bitmap? logo;
    readonly ToolTip tip=new();
    readonly ContextMenuStrip menu=new(), times=new();
    readonly ToolStripMenuItem showItem=new(), restoreItem=new(), exitItem=new();
    readonly System.Windows.Forms.Timer timer=new(){Interval=450};
    readonly FanControl fan=new();
    int profile=Preferences.Profile, seconds=Preferences.Seconds;
    int? lastArmoury;
    bool writing, reading, exiting, dialog;
    long nextSample, exitTime, lastSample;
    Metrics metrics;
    const int WidthDip=392, HeightDip=441;
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);

    internal PanelWindow()
    {
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        logo=Icon?.ToBitmap();
        FormBorderStyle=FormBorderStyle.None;
        AutoScaleMode=AutoScaleMode.None;
        BackColor=Draw.Background;
        ForeColor=Draw.Ink;
        StartPosition=FormStartPosition.Manual;
        DoubleBuffered=true;
        ShowInTaskbar=false;
        KeyPreview=true;
        Controls.AddRange(new Control[]{silent,balanced,turbo,boost,duration,curve,startup,language,hide});
        int index=0;
        foreach (Control item in Controls) item.TabIndex=index++;
        silent.Click+=(_,_)=>Switch(2);
        balanced.Click+=(_,_)=>Switch(0);
        turbo.Click+=(_,_)=>Switch(1);
        boost.Click+=(_,_)=>Boost();
        curve.Click+=(_,_)=>EditCurve();
        duration.Click+=(_,_)=>times.Show(duration,new Point(0,duration.Height));
        startup.Click+=(_,_)=>{
            try {Preferences.AutoStart=!Preferences.AutoStart;}
            catch (Exception ex) {Issue(ex.Message);}
            RefreshStartup();
        };
        language.Click+=(_,_)=>{
            if (exiting) return;
            try {
                SetEnglish(language.LanguageChoice ?? !English);
                ApplyLanguage();
            }
            catch (Exception ex) {Issue(ex.Message);}
        };
        hide.Click+=(_,_)=>Hide();
        foreach (var m in new[]{menu,times}) {
            m.ShowImageMargin=false;
            m.BackColor=Draw.Surface;
            m.ForeColor=Draw.Ink;
            m.Font=new Font("Microsoft YaHei UI",10);
            m.Renderer=new ToolStripProfessionalRenderer(new MenuColors()){RoundedEdges=false};
        }
        times.ShowCheckMargin=true;
        foreach (var sec in new[]{15,60,300}) {
            var option=new ToolStripMenuItem {Tag=sec};
            option.Click+=(_,_)=>{
                if (!fan.CanChange) return;
                seconds=sec;
                try {Preferences.Seconds=sec;} catch (Exception ex) {Issue(ex.Message);}
                State();
            };
            times.Items.Add(option);
        }
        times.Opening+=(_,_)=>{
            foreach (ToolStripMenuItem item in times.Items) item.Checked=Equals(item.Tag,seconds);
        };
        menu.Items.AddRange(new ToolStripItem[]{showItem,restoreItem,exitItem});
        showItem.Click+=(_,_)=>Reveal();
        menu.Opening+=(_,_)=>restoreItem.Available=fan.CanRestore && !exiting;
        restoreItem.Click+=(_,_)=>{
            if(exiting || !fan.CanRestore) return;
            fan.RestoreOnly();
            timer.Start();
            UpdateState();
        };
        exitItem.Click+=(_,_)=>ExitApp();
        tray.Icon=Icon;
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=(_,e)=>{if (e.Button==MouseButtons.Left) {if (Visible && ContainsFocus) Hide(); else Reveal();}};
        fan.Error+=Issue;
        timer.Tick+=(_,_)=>UpdateState();
        VisibleChanged+=(_,_)=>{
            if (Visible) { nextSample=0;RefreshStartup();RefreshArmoury();State();timer.Start(); }
            else { metrics=default;UpdateState(); }
        };
        Activated+=(_,_)=>RefreshStartup();
        KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Escape) Hide();};
        DpiChanged+=(_,_)=>BeginInvoke(ResizePanel);
        ApplyLanguage();
        tray.Visible=true;
    }
    void ApplyLanguage()
    {
        Text="NUC14SRK Fan Control";
        hide.AccessibleName=Pick("收起到托盘","Minimize to tray");
        tip.SetToolTip(hide,hide.AccessibleName);
        tip.SetToolTip(curve,Pick("点击「开始接管」后持续调速，收起到托盘仍运行。",
            "Click Start control to run the fan curve continuously, even in the tray."));
        tip.SetToolTip(duration,Pick("满转时长包含提速过程，到时恢复自动控制。",
            "The timer includes ramp-up. Automatic control resumes when it ends."));
        foreach (var button in new[]{silent,balanced,turbo})
            tip.SetToolTip(button,Pick("高亮跟随奥创中心的档位变化。点击可切换华硕性能档位和 Windows 电源模式。",
                "The highlight follows Armoury Crate changes. Click to set the ASUS performance mode and Windows power mode."));
        tip.SetToolTip(startup,Pick("登录 Windows 后在托盘启动，不切换性能模式","Start in the tray when you sign in without changing performance mode."));
        language.Set(Pick("界面语言","Language"),true,English);
        language.AccessibleName=Pick("界面语言，中文。切换至英文","Language, English. Switch to Chinese");
        tip.SetToolTip(language,Pick("Switch to English","切换至中文"));
        showItem.Text=Pick("显示面板","Show panel");
        restoreItem.Text=Pick("恢复自动","Restore auto");
        exitItem.Text=Pick("退出","Exit");
        foreach (ToolStripMenuItem item in times.Items) item.Text=LabelFor((int)item.Tag!);
        ResizePanel();
        RefreshStartup();
        State();
    }
    static string LabelFor(int time) => time==15 ? Pick("15 秒","15 sec") :
        English ? $"{time/60} min" : $"{time/60} 分钟";
    void RefreshStartup()
    {
        bool on=Preferences.AutoStart;
        startup.Set(Pick("开机自启","Auto-start"),true,on);
        startup.AccessibleName=startup.Text+(on?Pick("，已开启",", on"):Pick("，已关闭",", off"));
    }
    void ResizePanel()
    {
        int Px(int x)=>(int)Math.Round(x*DeviceDpi/96.0);
        void Place(Control item,int x,int y,int w,int h) => item.SetBounds(Px(x),Px(y),Px(x+w)-Px(x),Px(y+h)-Px(y));
        Size=new Size(Px(WidthDip),Px(HeightDip));
        Place(hide,344,9,32,32);
        Place(silent,19,207,113,45);
        Place(balanced,139,207,114,45);
        Place(turbo,260,207,113,45);
        Place(boost,19,264,233,49);
        Place(duration,259,264,114,49);
        Place(curve,19,322,354,45);
        Place(startup,19,391,English?105:95,35);
        Place(language,252,391,121,35);
        Invalidate(true);
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round=2;
        DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));
        ResizePanel();
    }
    internal void Reveal()
    {
        if (exiting) return;
        if (!Visible) {
            ResizePanel();
            var work=Screen.FromPoint(Cursor.Position).WorkingArea;
            Location=new Point(Math.Max(work.Left,work.Right-Width-12),Math.Max(work.Top,work.Bottom-Height-12));
            Show();
            ResizePanel();
        }
        Activate();
        BringToFront();
    }
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg==0x84 && m.Result==(IntPtr)1) {
            var p=PointToClient(new Point(unchecked((int)(long)m.LParam)));
            if (p.Y<50*DeviceDpi/96 && !hide.Bounds.Contains(p)) m.Result=(IntPtr)2;
        }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        float dpi=DeviceDpi/96f;
        g.ScaleTransform(dpi,dpi);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        if (logo is not null) g.DrawImage(logo,new Rectangle(18,13,25,25));
        Draw.Text(g,"NUC14SRK Fan Control",49,25,16,Draw.Ink,true,latin:true);
        Draw.Text(g,"v"+Application.ProductVersion,333,26,11,Draw.Muted,latin:true,end:true);
        Draw.Sensor(g,20,true,metrics.Cpu,metrics.CpuRpm);
        Draw.Sensor(g,200,false,metrics.Gpu,metrics.GpuRpm);
        Draw.Text(g,Pick("性能模式","Performance mode"),21,188,14,Draw.Ink,true);
        Draw.Text(g,Pick("奥创中心映射","Armoury Crate mapping"),371,189,12,Draw.Muted,end:true);
        using var line=new Pen(Draw.Edge);
        g.DrawLine(line,20,382,372,382);
    }
    void State()
    {
        bool free=!writing && !exiting;
        bool change=free && fan.CanChange;
        silent.Set(Pick("静音","Silent"),change,profile==2);
        balanced.Set(Pick("平衡","Balanced"),change,profile==0);
        turbo.Set(Pick("增强","Turbo"),change,profile==1);
        boost.Set(fan.ButtonText,free && fan.CanClick,fan.InControl);
        string hint=fan.CanRestore ? Pick("点击恢复自动控制","Click to restore automatic control.") :
            fan.Issue ?? (fan.NeedsSetup ? Pick("需要 Windows 管理员确认","Requires Windows administrator approval.") :
                Pick("按所选时长逐渐加速至满转，到时恢复自动。请勿同时运行 MyASUS 风扇诊断。",
                    "Ramp up to full speed for the selected time. Do not run MyASUS fan diagnostics at the same time."));
        if (tip.GetToolTip(boost)!=hint) tip.SetToolTip(boost,hint);
        duration.Set(fan.OnCurve ? Pick("持续调速","Continuous") : fan.Countdown.Length==0?LabelFor(seconds):fan.Countdown,change);
        string info=fan.OnCurve ? fan.CurveText.Length>0?fan.CurveText:Pick("读取温度…","Reading…") : Pick("编辑曲线","Edit curve");
        curve.Set(fan.OnCurve?Pick("曲线接管中","Curve active"):Pick("曲线接管","Fan curve"),change && fan.Installed && fan.CanClick,fan.OnCurve);
        curve.Detail=info;
        string title=fan.OnCurve ? Pick("NUC14SRK Fan Control · 曲线接管 · ","NUC14SRK Fan Control · Fan curve · ")+info :
            fan.InControl ? "NUC14SRK Fan Control · "+fan.ButtonText+" "+fan.Countdown : Text+" · v"+Application.ProductVersion;
        if (tray.Text!=title) tray.Text=title;
    }
    void RefreshArmoury()
    {
        // A stale selection in Armoury must not undo a later click in this panel.
        if (writing || exiting || Preferences.ArmouryProfile() is not int selected || selected==lastArmoury) return;
        lastArmoury=selected;
        profile=selected;
    }
    async void Switch(int target)
    {
        if (!fan.CanChange || writing || exiting) return;
        writing=true;
        State();
        try
        {
            uint status=await Task.Run(()=>Hardware.SetProfile(target));
            lastArmoury=Preferences.ArmouryProfile() ?? lastArmoury;
            profile=target;
            Invalidate();
            Preferences.Profile=target;
            if (status!=0) Issue(Pick($"华硕已接收切档命令。Windows 电源模式未同步，错误码 {status}。",
                $"ASUS accepted the mode change. Windows power mode did not sync. Error {status}."));
        }
        catch (Exception ex) {Issue(ex.Message);}
        finally {writing=false;State();}
    }
    void EditCurve()
    {
        if (!fan.Installed || !fan.CanChange || !fan.CanClick || writing || exiting || dialog) return;
        try
        {
            using var editor=new CurveDialog(CurveProfile.Load());
            if (editor.ShowDialog(this)!=DialogResult.OK || exiting || !fan.CanChange || !fan.CanClick) return;
            var verb=CurveProfile.Encode(editor.Values);
            CurveProfile.Save(verb); // settings only; never resume a session automatically
            fan.BeginCurve(verb);
            UpdateState();
        }
        catch (Exception ex) {Issue(ex.Message);}
    }
    async void Boost()
    {
        if (!fan.CanClick || writing || exiting) return;
        if (fan.CanRestore) {
            fan.RestoreOnly();
            UpdateState();
            return;
        }
        if (fan.Issue is string problem) {
            Issue(problem);
            if (fan.Idle) fan.Reload();
            UpdateState();
            return;
        }
        if (fan.NeedsSetup)
        {
            string confirm=fan.Health==ServiceHealth.Upgrade ?
                Pick("已安装的风扇服务版本与面板不匹配。更新服务？需要 Windows 管理员确认。",
                    "The installed service does not match this panel. Update it? Windows will ask for administrator approval.") :
                Pick("安装本机按需风扇和温度服务？需要 Windows 管理员确认。",
                    "Install the on-demand fan and temperature service? Windows will ask for administrator approval.");
            if (MessageBox.Show(this,confirm,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
            writing=true;
            State();
            try { await NucFanClient.Install(); fan.Reload(); }
            catch (Exception ex) {Issue(ex.Message);}
            finally {writing=false;State();}
            return;
        }
        fan.Toggle(seconds);
        UpdateState();
    }
    async void Sample()
    {
        reading=true;
        long began=Environment.TickCount64;
        try
        {
            var sample=await Task.Run(Hardware.Read);
            if (IsDisposed) return;
            fan.Verify(sample,began);
            if (Visible && metrics!=sample) {
                metrics=sample;
                Invalidate();
            }
            lastSample=began;
        }
        catch (Exception) { metrics=default; Invalidate(); }
        finally { reading=false; }
    }
    void UpdateState()
    {
        if (IsDisposed || Disposing) return;
        long now=Environment.TickCount64;
        fan.Tick(Visible,exiting);
        if (Visible || fan.Checking) {
            if (now-lastSample>5000 && metrics!=default) {metrics=default;Invalidate();}
            if (!reading && now>=nextSample && (fan.Installed || fan.NeedsSetup || fan.Checking)) {
                nextSample=now+(fan.InControl || fan.Checking ? 820:1260);
                if (Visible) RefreshArmoury();
                Sample();
            }
        }
        State();
        if (exiting && ((!writing && fan.Idle) || now-exitTime>18000)) {
            timer.Stop();
            tray.Visible=false;
            Application.ExitThread();
        }
        else if (!exiting && !Visible && fan.Idle) timer.Stop();
    }
    void Issue(string reason)
    {
        if (dialog || IsDisposed) return;
        if (!Visible) {tray.ShowBalloonTip(5000,Text,reason,ToolTipIcon.Warning);return;}
        dialog=true;
        try {MessageBox.Show(this,reason,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally {dialog=false;}
    }
    void ExitApp()
    {
        if (exiting) return;
        exiting=true;
        exitTime=Environment.TickCount64;
        timer.Start();
        if (Visible) Hide(); else UpdateState();
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason==CloseReason.UserClosing) {e.Cancel=true;Hide();}
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed) {
            timer.Dispose();
            fan.Dispose();
            tray.Dispose();
            logo?.Dispose();
            times.Dispose();
            menu.Dispose();
            tip.Dispose();
        }
        base.Dispose(disposing);
    }
    sealed class MenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected=>Draw.C(0x293F5A);
        public override Color MenuItemBorder=>Draw.C(0x446286);
        public override Color MenuBorder=>Draw.Edge;
        public override Color ToolStripDropDownBackground=>Draw.Surface;
        public override Color ImageMarginGradientBegin=>Draw.Surface;
        public override Color ImageMarginGradientMiddle=>Draw.Surface;
        public override Color ImageMarginGradientEnd=>Draw.Surface;
        public override Color CheckBackground=>Draw.Surface;
        public override Color CheckSelectedBackground=>Draw.Surface;
    }
}
