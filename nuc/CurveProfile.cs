// NUC14SRK Fan Control, GPL-3.0-or-later
using Microsoft.Win32;
using System.Globalization;

namespace NucFanControl;

internal static class CurveProfile
{
    internal const string Prefix="track:";
    internal static string Encode(int[] points)
    {
        if (!CurveDialog.ValidPoints(points)) throw new ArgumentOutOfRangeException(nameof(points));
        return Prefix+string.Join(":",points.Select(v=>v.ToString(CultureInfo.InvariantCulture)));
    }
    static int[]? Decode(string? text,bool allowMigration=false)
    {
        if (text==null || text.Length>40) return null;
        // Previous preferences carried a duration. Only migrate the points,
        // and only while loading the editor. A timed request is never executed.
        bool five=allowMigration && text.StartsWith("curve:",StringComparison.Ordinal);
        bool six=allowMigration && text.StartsWith("curve6:",StringComparison.Ordinal);
        if (!five && !six && !text.StartsWith(Prefix,StringComparison.Ordinal)) return null;
        var fields=text.Split(':');
        int first=five || six ? 2 : 1;
        if (fields.Length!=first+(five?5:6)) return null;
        if (first==2 && fields[1] is not ("10" or "60" or "180" or "300")) return null;
        var points=new int[6];
        for (int i=first;i<fields.Length;i++)
            if (!int.TryParse(fields[i],NumberStyles.None,CultureInfo.InvariantCulture,out points[i-first])) return null;
        if (five) {
            if(points[4]!=100) return null;
            points[4]=Math.Max(points[3],95);
            points[5]=100;
        }
        return CurveDialog.ValidPoints(points) && (first==2 || Encode(points)==text) ? points : null;
    }
    internal static bool Valid(string text) => Decode(text)!=null;
    internal static int[] Load() => Decode(Preferences.Setting("Curve") as string,true)
        ?? (int[])CurveDialog.Recommended.Clone();
    internal static void Save(string text)
    {
        if (Valid(text)) Registry.SetValue(Preferences.Key,"Curve",text);
    }
}
