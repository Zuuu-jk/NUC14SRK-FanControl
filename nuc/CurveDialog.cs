// NUC14SRK Fan Control, GPL-3.0-or-later
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NucFanControl;

// Only edit a private copy. Opening or cancelling the editor never touches hardware.
internal sealed class CurveDialog : Form
{
    internal const int MinOutput=60;
    internal static readonly int[] Temperatures={40,55,65,75,85,100};
    internal static readonly int[] Recommended={60,65,75,90,95,100};
    internal static int Floor(int i) => Temperatures[i] switch { 100=>100,85=>90,75=>80,_=>MinOutput };
    internal static bool ValidPoints(int[]? points) => points!=null && points.Length==Temperatures.Length &&
        points.Select((v,i)=>v>=Floor(i) && v<=100 && (i==0 || v>=points[i-1])).All(v=>v);
    internal int[] Values {get;}

    const int W=488,H=435;
    static string ContinuousHint => Ui.Pick("收起到托盘后继续调速，点击「恢复自动」结束。",
        "Runs in the tray. Choose “Restore auto” to stop.");
    static string ProtectionHint => Ui.Pick("锁屏、休眠、CPU 达到 102°C 或 GPU 达到 88°C 时恢复自动。",
        "Auto resumes on lock, sleep, CPU ≥ 102°C or GPU ≥ 88°C.");
    const float LeftX=76,RightX=433,TopY=111,BottomY=218;
    readonly Tile close=new("close","",Ui.Pick("关闭","Close")), apply=new("boost",Ui.Pick("开始接管","Start control"));
    readonly Choice minus=new("−"), plus=new("+"), reset=new(Ui.Pick("恢复推荐","Defaults")), cancel=new(Ui.Pick("取消","Cancel"));
    int selected=2,drag=-1,hover=-1;
    float scale=1,grab;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int bytes);

    internal CurveDialog(int[] initial)
    {
        Values=(int[])(ValidPoints(initial)?initial:Recommended).Clone();
        Text=Ui.Pick("双风扇曲线","Dual fan curve");
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        AutoScaleMode=AutoScaleMode.None;
        ShowInTaskbar=false;
        DoubleBuffered=true;
        BackColor=Draw.Background;
        ForeColor=Draw.Ink;
        KeyPreview=true;
        Controls.AddRange(new Control[]{minus,plus,reset,cancel,apply,close});
        int tab=0;
        foreach (Control item in Controls) item.TabIndex=tab++;
        minus.Click+=(_,_)=>Adjust(Values[selected]-1);
        plus.Click+=(_,_)=>Adjust(Values[selected]+1);
        reset.Click+=(_,_)=>{
            for(int i=0;i<Values.Length;i++) Values[i]=Math.Clamp(Recommended[i],MinOutput,100);
            selected=2;
            UpdateEditor();
        };
        cancel.DialogResult=close.DialogResult=DialogResult.Cancel;
        CancelButton=cancel;
        apply.DialogResult=DialogResult.OK;
        apply.AccessibleDescription=ContinuousHint+(Ui.English?" ":"")+ProtectionHint;
        DpiChanged+=(_,_)=>BeginInvoke((Action)(()=>Arrange(Screen.FromControl(this).WorkingArea,false)));
        UpdateEditor();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        int round=2;
        DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));
        Arrange(Screen.FromControl(Owner??this).WorkingArea,true);
    }

    void Arrange(Rectangle work,bool center)
    {
        scale=Math.Min(DeviceDpi/96f,Math.Min((work.Width-16f)/W,(work.Height-16f)/H));
        int Px(int n)=>(int)Math.Round(n*scale);
        void Place(Control c,int x,int y,int w,int h) =>
            c.SetBounds(Px(x),Px(y),Px(x+w)-Px(x),Px(y+h)-Px(y));
        var target=Owner?.Bounds??work;
        Size=new Size(Px(W),Px(H));
        int left=center ? target.Left+(target.Width-Width)/2 : Left;
        int top=center ? target.Top+(target.Height-Height)/2 : Top;
        Location=new Point(Math.Clamp(left,work.Left+6,work.Right-Width-6),
            Math.Clamp(top,work.Top+6,work.Bottom-Height-6));
        Place(close,441,9,32,32);
        Place(minus,298,268,42,37);
        Place(plus,426,268,42,37);
        Place(reset,19,373,113,44);
        Place(cancel,140,373,100,44);
        Place(apply,248,373,221,44);
        Invalidate(true);
    }

    int Low => selected==0 ? MinOutput : Math.Max(Floor(selected),Values[selected-1]);
    int High => selected==Values.Length-1 ? 100 : Values[selected+1];
    void Adjust(int output)
    {
        int next=Math.Clamp(output,Low,High);
        if(next==Values[selected]) return;
        Values[selected]=next;
        UpdateEditor();
    }
    void UpdateEditor()
    {
        minus.Enabled=Values[selected]>Low;
        plus.Enabled=Values[selected]<High;
        string label=Ui.Pick($"{Temperatures[selected]}°C 的输出，当前 {Values[selected]}%",
            $"output at {Temperatures[selected]}°C, currently {Values[selected]}%");
        minus.AccessibleName=Ui.Pick("调低 ","Decrease ")+label;
        plus.AccessibleName=Ui.Pick("调高 ","Increase ")+label;
        Invalidate();
    }

    static float X(int i) => LeftX+(RightX-LeftX)*(Temperatures[i]-Temperatures[0])/
        (Temperatures[^1]-Temperatures[0]);
    static float Y(int percent) => BottomY-(BottomY-TopY)*(percent-MinOutput)/(100-MinOutput);
    int Hit(float x,float y)
    {
        if (x<LeftX-24 || x>RightX+24 || y<TopY-9 || y>BottomY+31) return -1;
        for (int i=0;i<Values.Length-1;i++) if(x<(X(i)+X(i+1))/2) return i;
        return Values.Length-1;
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left) return;
        float y=e.Y/scale;
        int i=Hit(e.X/scale,y);
        if(i<0) return;
        selected=i;
        UpdateEditor();
        if(i==Values.Length-1 || y>BottomY+11) return;
        drag=i;
        // Clicking to select a point does not change it. Preserve the grab
        // offset when dragging instead of jumping the curve under the cursor.
        grab=y-Y(Values[i]);
        Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (drag>=0 && Capture) {
            float pct=MinOutput+(BottomY-e.Y/scale+grab)*(100-MinOutput)/(BottomY-TopY);
            Adjust((int)Math.Round(pct));
            Cursor=Cursors.SizeNS;
            return;
        }
        int hit=Hit(e.X/scale,e.Y/scale);
        if(hover!=hit) {hover=hit;Invalidate();}
        Cursor=hit<0 ? Cursors.Default : hit==Values.Length-1 || e.Y/scale>BottomY+11
            ? Cursors.Hand : Cursors.SizeNS;
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if(e.Button==MouseButtons.Left) {drag=-1;Capture=false;}
        base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if(!Capture) drag=-1;
        base.OnMouseCaptureChanged(e);
    }
    protected override void OnMouseLeave(EventArgs e)
    {
        hover=-1;
        Cursor=Cursors.Default;
        Invalidate();
        base.OnMouseLeave(e);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
    {
        if(drag<0 && keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down) {
            if (keyData==Keys.Left || keyData==Keys.Right) {
                selected=Math.Clamp(selected+(keyData==Keys.Left?-1:1),0,Values.Length-1);
                UpdateEditor();
            }
            else Adjust(Values[selected]+(keyData==Keys.Up?1:-1));
            return true;
        }
        return base.ProcessCmdKey(ref msg,keyData);
    }
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if(m.Msg==0x84 && m.Result==(IntPtr)1 && close!=null) {
            var p=PointToClient(new Point(unchecked((int)(long)m.LParam)));
            if(p.Y<44*scale && !close.Bounds.Contains(p)) m.Result=(IntPtr)2;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        Draw.Glyph(g,"fan",31,26,1.04f,Draw.Blue);
        Draw.Text(g,Text,51,25,17,Draw.Ink,true);
        Draw.Text(g,Ui.Pick("双扇按较高的散热需求同步调节。GPU 达到 85°C 时满转。",
            "Both fans use the higher target. Full speed when the GPU hits 85°C."),21,51,13,Draw.Muted);
        Draw.Box(g,new(20,69,448,187),12,Draw.Surface,Draw.Edge);
        Draw.Text(g,Ui.Pick("CPU 温度与 PWM","CPU temp & PWM"),35,88,13,Draw.Ink,true);
        Draw.Text(g,Ui.Pick($"上下拖动节点调整，{Temperatures[^1]}°C 固定满转",
            $"Drag points vertically. {Temperatures[^1]}°C is fixed at 100%."),451,88,12,Draw.Muted,end:true);
        using var grid=new Pen(Draw.Edge);
        using var guide=new Pen(Draw.C(0x3F4550)){DashStyle=DashStyle.Dot};
        for (int i=0;i<=4;i++) {
            int value=MinOutput+(int)Math.Round(i*(100-MinOutput)/4f);
            float y=Y(value);
            g.DrawLine(grid,LeftX,y,RightX,y);
            Draw.Text(g,value+"%",61,y,11,Draw.Muted,latin:true,end:true);
        }
        PointF[] points=new PointF[Values.Length];
        for(int i=0;i<Values.Length;i++) {
            points[i]=new PointF(X(i),Y(Values[i]));
            g.DrawLine(guide,X(i),TopY,X(i),BottomY);
        }
        using var path=new GraphicsPath();
        path.AddLines(points);
        path.AddLine(RightX,BottomY,LeftX,BottomY);
        path.CloseFigure();
        using var fill=new LinearGradientBrush(new PointF(0,TopY),new PointF(0,BottomY+1),
            Color.FromArgb(75,Draw.Blue),Color.FromArgb(5,Draw.Blue));
        g.FillPath(fill,path);
        using var line=new Pen(Draw.Blue,2.4f){LineJoin=LineJoin.Round};
        g.DrawLines(line,points);
        using var glow=new SolidBrush(Color.FromArgb(60,Draw.Blue));
        using var dot=new SolidBrush(Draw.Blue);
        using var core=new SolidBrush(Draw.Surface);
        for(int i=0;i<points.Length;i++) {
            float x=points[i].X,y=points[i].Y;
            bool active=selected==i;
            if(active || hover==i) g.FillEllipse(glow,x-10,y-10,20,20);
            g.FillEllipse(dot,x-5,y-5,10,10);
            if(!active) g.FillEllipse(core,x-3,y-3,6,6);
            Draw.Text(g,Values[i]+"%",x,y+(y<TopY+17?17:-17),12,
                active?Draw.Blue:Draw.Ink,true,true,true);
            Draw.Text(g,Temperatures[i]+"°C",x,239,12,active?Draw.Blue:Draw.Muted,active,true,true);
        }
        Draw.Text(g,Ui.Pick($"{Temperatures[selected]}°C 输出",$"Output at {Temperatures[selected]}°C"),21,286,14,Draw.Ink,true);
        string range=Low==High?Ui.Pick($"固定 {Low}%",$"Fixed at {Low}%"):Ui.Pick($"可调 {Low}–{High}%",$"Range {Low}–{High}%");
        Draw.Text(g,range,Ui.English?157:116,287,12,Draw.Muted);
        Draw.Text(g,Values[selected]+"%",383,286,17,Draw.Blue,true,true,true);
        Draw.Text(g,Ui.Pick("持续接管","Continuous"),21,327,14,Draw.Blue,true);
        Draw.Text(g,ContinuousHint,Ui.English?121:93,327,13,Draw.Ink);
        Draw.Text(g,ProtectionHint,21,350,12,Draw.Muted);
    }

    sealed class Choice : Button
    {
        bool hot,down;
        public Choice(string text)
        {
            Text=AccessibleName=text;
            BackColor=Draw.Background;
            Cursor=Cursors.Hand;
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);
        }
        protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hot=down=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            float ratio=Parent is CurveDialog dialog ? dialog.scale : DeviceDpi/96f;
            float w=Width/ratio,h=Height/ratio;
            g.Clear(Draw.Background);
            g.ScaleTransform(ratio,ratio);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var surface=hot&&Enabled?Draw.C(down?0x343C47:0x2C3039):Draw.Surface;
            var border=Focused && ShowFocusCues ? Draw.C(0x659EE5):Draw.Edge;
            Draw.Box(g,new(1,1,w-2,h-2),9,surface,border);
            bool sign=Text=="+" || Text=="−";
            Draw.Text(g,Text,w/2,h/2,sign?22:14,Enabled?Draw.Ink:Draw.C(0x676F7D),false,sign,true);
        }
    }
}
