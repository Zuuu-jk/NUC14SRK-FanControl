# Original icon for NUC Fan Control, GPL-3.0-or-later. Windows PowerShell.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$refs = if ($PSEdition -eq 'Desktop') { 'System.Drawing' } else {
    Get-ChildItem -LiteralPath $PSHOME -File | Where-Object { $_.Name -match '^(System.Drawing.*|System.*Windows.Core|System.Drawing.Primitives|System.Private.Windows.GdiPlus)\.dll$' } | ForEach-Object FullName
}
Add-Type -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class NucIcon {
    static byte[] Frame(int size) {
        using(var bitmap=new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(bitmap))
        using(var buf=new MemoryStream())
        using(var navy=new SolidBrush(Color.FromArgb(22,31,51)))
        using(var white=new SolidBrush(Color.FromArgb(236,247,255)))
        using(var blade=new GraphicsPath()) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/128f,size/128f);
            g.TranslateTransform(64,64);
            g.FillEllipse(navy,-63,-63,126,126);
            blade.AddBezier(-8,-16,-10,-39,10,-58,29,-43);
            blade.AddBezier(29,-43,37,-35,14,-34,6,-16);
            blade.CloseFigure();
            for (int i=0;i<6;i++) {
                using (var ink=new SolidBrush(Color.FromArgb(93+i*14,218-i*13,255)))
                    g.FillPath(ink,blade);
                g.RotateTransform(60);
            }
            g.FillEllipse(white,-10,-10,20,20);
            bitmap.Save(buf,ImageFormat.Png);
            return buf.ToArray();
        }
    }
    public static void Write(string path) {
        var sizes=new int[]{16,20,24,32,40,48,64,128,256};
        var frames=Array.ConvertAll(sizes,s=>Frame(s));
        using(var file=new BinaryWriter(File.Create(path))) {
            file.Write((short)0);file.Write((short)1);file.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++) {
                file.Write((byte)sizes[i]);file.Write((byte)sizes[i]);file.Write((short)0);
                file.Write((short)1);file.Write((short)32);file.Write(frames[i].Length);
                file.Write(offset);offset+=frames[i].Length;
            }
            foreach(var b in frames) file.Write(b);
        }
    }
}
'@
[NucIcon]::Write((Join-Path $PSScriptRoot '..\nuc\favicon.ico'))
