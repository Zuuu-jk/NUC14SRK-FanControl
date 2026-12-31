// NUC14SRK Fan Control, GPL-3.0-or-later
using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace NucFanControl;

internal static class Draw
{
    internal static Color C(int hex) => Color.FromArgb((hex>>16)&255,(hex>>8)&255,hex&255);
    internal static readonly Color Ink=C(0xF0F3F9), Muted=C(0xABAFBD), Background=C(0x16181D),
        Surface=C(0x202329), Edge=C(0x333740), Blue=C(0x82B8FF), Purple=C(0xBDACFF);
    internal static void Box(Graphics g,RectangleF r,float radius,Color fill,Color? border=null)
    {
        using var path=new GraphicsPath();
        float d=radius*2;
        path.AddArc(r.Left,r.Top,d,d,180,90);
        path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
        path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure();
        using var brush=new SolidBrush(fill);
        g.FillPath(brush,path);
        if (border.HasValue) {using var pen=new Pen(border.Value,1);g.DrawPath(pen,path);}
    }
    internal static float Text(Graphics g,string text,float x,float cy,float size, Color color,
        bool strong=false, bool latin=false, bool center=false, bool end=false)
    {
        using var font=new Font(latin ? "Segoe UI" : "Microsoft YaHei UI", size,
            strong ? FontStyle.Bold : FontStyle.Regular,GraphicsUnit.Pixel);
        using var ink=new SolidBrush(color);
        using var fmt=new StringFormat(StringFormat.GenericTypographic) { LineAlignment=StringAlignment.Center,
            Alignment=center ? StringAlignment.Center : end ? StringAlignment.Far : StringAlignment.Near,
            FormatFlags=StringFormatFlags.NoWrap|StringFormatFlags.NoClip };
        g.DrawString(text,font,ink,new PointF(x,cy),fmt);
        return g.MeasureString(text,font,800,fmt).Width;
    }
    internal static void Glyph(Graphics g,string icon,float x,float y,float scale,Color color)
    {
        var state=g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(scale,scale);
        using var p=new Pen(color,1.7f) {StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round};
        using var b=new SolidBrush(color);
        switch(icon)
        {
            case "fan":
                g.FillEllipse(b,-2,-2,4,4);
                for(int i=0;i<4;i++) {
                    using var path=new GraphicsPath();
                    path.AddBezier(0,-3,-6,-8,0,-12,5,-8);
                    path.AddBezier(5,-8,7,-6,7,-4,2,-2);
                    path.CloseFigure();
                    g.FillPath(b,path);
                    g.RotateTransform(90);
                }
                break;
            case "cpu":
                g.DrawRectangle(p,-7,-7,14,14);
                g.DrawRectangle(p,-3,-3,6,6);
                for(int i=0;i<4;i++){
                    for(int j=-4;j<5;j+=4) g.DrawLine(p,j,-7,j,-10);
                    g.RotateTransform(90);
                }
                break;
            case "gpu":
                g.DrawLine(p,-10,-8,-10,9);
                g.DrawRectangle(p,-10,-6,20,12);
                g.DrawEllipse(p,-6,-3,6,6);
                g.DrawLine(p,4,-2,6,-2);
                g.DrawLine(p,4,2,6,2);
                g.DrawLine(p,-5,9,4,9); break;
            case "silent":
                g.DrawBezier(p,-6,6,-13,-6,-1,-5,8,-9);
                g.DrawBezier(p,8,-9,10,2,5,10,-6,6);
                g.DrawLine(p,-9,9,3,-3); break;
            case "balanced":
                g.DrawEllipse(p,-9,-9,18,18);
                g.DrawLine(p,-5,-2,5,-2);
                g.DrawLine(p,-5,2,5,2); break;
            case "turbo":
                g.DrawPolygon(p,new Point[]{new(2,-10),new(-7,1),new(-1,1),new(-3,10),new(7,-2),new(1,-2)}); break;
            case "close": g.DrawLine(p,-5,-5,5,5);g.DrawLine(p,5,-5,-5,5);break;
            case "arrow": g.DrawLines(p,new Point[]{new(-4,-2),new(0,2),new(4,-2)}); break;
            case "curve":
                g.DrawLines(p,new Point[]{new(-10,6),new(-3,3),new(3,-5),new(10,-8)});
                foreach (var t in new Point[]{new(-10,6),new(-3,3),new(3,-5),new(10,-8)})
                    g.FillEllipse(b,t.X-2,t.Y-2,4,4);
                break;
        }
        g.Restore(state);
    }
    internal static void Sensor(Graphics g,float x,bool cpu,int? value,int? rpm)
    {
        var accent=cpu?Blue:Purple;
        Box(g,new(x,53,172,113),12,Surface,Edge);
        Glyph(g,cpu?"cpu":"gpu",x+23,75,.81f,accent);
        Text(g,cpu?"CPU":"GPU",x+39,74,14,accent,true,true);
        float w=Text(g,value?.ToString()??"—",x+14,106,34,Ink,true,true);
        Text(g,"°C",x+18+w,105,19,Muted,false,true);
        Glyph(g,"fan",x+23,144,.78f,Muted);
        float number=Text(g,rpm?.ToString()??"—",x+39,143,15,Ink,true,true);
        Text(g,"RPM",x+45+number,144,12,Muted,false,true);
    }
}

internal sealed class Tile : Button
{
    const float LanguageTrack=35, SwitchWidth=32;
    internal bool? LanguageChoice {get;private set;}
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Selected {get;private set;}
    internal string Kind {get;}
    string detail="";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string Detail
    {
        set { if (detail!=value) { detail=value; AccessibleName=Text+" "+value; Invalidate(); } }
    }
    bool hot,down;
    internal Tile(string kind,string caption,string? accessible=null)
    {
        Kind=kind;
        Text=caption;
        AccessibleName=accessible??caption;
        FlatStyle=FlatStyle.Flat;
        FlatAppearance.BorderSize=0;
        UseVisualStyleBackColor=false;
        BackColor=Draw.Background;
        Cursor=Cursors.Hand;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
    }
    internal void Set(string text,bool enabled,bool selected=false)
    {
        if (Text!=text) {Text=text;if (Kind!="close") AccessibleName=text;}
        if (Enabled!=enabled) Enabled=enabled;
        if (Selected!=selected) {Selected=selected;Invalidate();}
    }
    protected override void OnMouseEnter(EventArgs e) {hot=true;Invalidate();base.OnMouseEnter(e);}
    protected override void OnMouseLeave(EventArgs e) {hot=false;down=false;Invalidate();base.OnMouseLeave(e);}
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Kind=="language" && e.Button==MouseButtons.Left) {
            float x=e.X*96f/DeviceDpi;
            LanguageChoice=x<LanguageTrack ? false : x>LanguageTrack+SwitchWidth ? true : null;
        }
        down=true;Invalidate();base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        down=false;Invalidate();base.OnMouseUp(e);
        LanguageChoice=null;
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) LanguageChoice=null;
        base.OnMouseCaptureChanged(e);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        float dpi=DeviceDpi/96f,w=Width/dpi,h=Height/dpi,x=w/2,y=h/2;
        g.Clear(Draw.Background);
        g.ScaleTransform(dpi,dpi);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        bool hover=hot && Enabled;
        var ink=!Enabled ? Draw.C(0x969BA6) : Draw.Ink;
        Color hoverBg=Draw.C(down?0x313744:0x2C3039);
        RectangleF r=new(1,1,w-2,h-2);
        if (Kind=="close") {
            if(hover) Draw.Box(g,r,7,hoverBg);
            Draw.Glyph(g,"close",x,y,1,hover?ink:Draw.Muted);
        }
        else if (Kind is "start" or "language") {
            bool language=Kind=="language";
            float left=language ? LanguageTrack : w-SwitchWidth-1;
            if (language) {
                Draw.Text(g,"中文",1,y,12.5f,Selected?Draw.Muted:Draw.Blue,!Selected);
                Draw.Text(g,"English",w-1,y,13,Selected?Draw.Blue:Draw.Muted,Selected,true,end:true);
            }
            else Draw.Text(g,Text,1,y,12.5f,ink,latin:Ui.English);
            bool accent=language || Selected;
            Draw.Box(g,new(left,y-9,SwitchWidth,18),9,accent ?
                (hover?Draw.C(0xA5CDFF):Draw.Blue) : Draw.C(hover?0x555D6D:0x424752));
            using var b=new SolidBrush(accent?Draw.Background:Draw.Ink);
            g.FillEllipse(b,left+(Selected?17:3),y-6,12,12);
        }
        else if (Kind=="boost") {
            var fill=!Enabled?Draw.Surface:Selected?Draw.C(0xFAC181):Draw.C(hover?(down?0x639EEE:0xA5CDFF):0x82B8FF);
            Draw.Box(g,r,9,fill);
            Color c=Enabled ? Draw.C(0x101F33) : ink;
            float width=Draw.Text(g,Text,x+13,y,15,c,true,Ui.English,true);
            Draw.Glyph(g,"fan",x-width/2-14,y,.9f,c);
        }
        else if (Kind=="curve") {
            var c=Selected?Draw.Blue:ink;
            Draw.Box(g,r,9,Selected?Draw.C(0x20334D):hover?hoverBg:Draw.Surface,Selected?Draw.C(0x659EE5):Draw.Edge);
            Draw.Glyph(g,"curve",24,y,.87f,Enabled||Selected?Draw.Blue:Draw.Muted);
            Draw.Text(g,Text,46,y,14,c,true);
            Draw.Text(g,detail,w-(Enabled?36:16),y,13,Selected?Draw.Blue:Draw.Muted,end:true);
            if (Enabled) {
                using var pen=new Pen(Draw.Muted,1.6f);
                g.DrawLines(pen,new PointF[]{new(w-23,y-4),new(w-19,y),new(w-23,y+4)});
            }
        }
        else if (Kind=="duration") {
            Draw.Box(g,r,9,hover?hoverBg:Draw.Surface,Draw.Edge);
            Draw.Text(g,Text,x-(Enabled?9:0),y,14,ink,false,false,true);
            if (Enabled) Draw.Glyph(g,"arrow",w-19,y,1,Draw.Muted);
        }
        else {
            Draw.Box(g,r,9,Selected ? Draw.C(hover?0x283E5B:0x20334D) : hover?hoverBg:Draw.Surface,
                Selected?Draw.C(0x659EE5):Draw.Edge);
            Color c=Selected?Draw.Blue:ink;
            float width=Draw.Text(g,Text,x+12,y,14,c,Selected,Ui.English,true);
            Draw.Glyph(g,Kind,x-10-width/2,y,.86f,c);
        }
        if (Focused && ShowFocusCues) {
            using var pen=new Pen(Draw.Muted,1){DashStyle=DashStyle.Dot};
            g.DrawRectangle(pen,3,3,w-6,h-6);
        }
    }
}
