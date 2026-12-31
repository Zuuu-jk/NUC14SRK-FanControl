# Package the original NUC14SRK Fan Control artwork as a multi-size Windows icon.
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
    static byte[] Frame(Image source,int size) {
        using(var bitmap=new Bitmap(size,size,PixelFormat.Format32bppArgb))
        using(var g=Graphics.FromImage(bitmap))
        using(var buf=new MemoryStream())
        {
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            g.DrawImage(source,new Rectangle(0,0,size,size));
            bitmap.Save(buf,ImageFormat.Png);
            return buf.ToArray();
        }
    }
    public static void Write(string png,string path) {
        var sizes=new int[]{16,20,24,32,40,48,64,96,128,256};
        byte[][] frames;
        using(var source=Image.FromFile(png))
            frames=Array.ConvertAll(sizes,s=>s==source.Width && s==source.Height ? File.ReadAllBytes(png) : Frame(source,s));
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
[NucIcon]::Write((Join-Path $PSScriptRoot '..\docs\icon.png'), (Join-Path $PSScriptRoot '..\nuc\NUC14SRK.ico'))
