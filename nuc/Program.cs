// NUC14SRK Fan Control, GPL-3.0-or-later. Only explicit user actions change a profile.
using Microsoft.Win32;
using System.Text.Json;

namespace NucFanControl;

internal static class Ui
{
    internal static bool English {get; private set;}=Preferences.English;
    internal static string Pick(string chinese,string english) => English ? english : chinese;
    internal static void SetEnglish(bool value)
    {
        if (English==value) return;
        Preferences.English=value;
        English=value;
    }
}

internal static class Preferences
{
    const string Run=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string Key=@"HKEY_CURRENT_USER\Software\NUC14SRK-FanControl";
    const string Name="NUC14SRK Fan Control";
    const string LegacyName="GHelper-NUC";
    // Upgrades read prior values per setting, without changing the old installation.
    internal static object? Setting(string name) => Registry.GetValue(Key,name,null)
        ?? Registry.GetValue(@"HKEY_CURRENT_USER\Software\"+LegacyName,name,null);
    static string Command => $"\"{Application.ExecutablePath}\" --tray";
    internal static bool English
    {
        get {
            try {return Setting("Language") is "en";}
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {return false;}
        }
        set => Registry.SetValue(Key,"Language",value ? "en" : "zh-CN");
    }
    public static bool AutoStart
    {
        get => string.Equals(Registry.GetValue(Run,Name,null) as string, Command,StringComparison.OrdinalIgnoreCase);
        set {
            var old=Registry.GetValue(Run,Name,null);
            if (old!=null && !AutoStart) throw new IOException(Ui.Pick("已有同名登录项，请先检查其路径。","A startup entry with this name already exists. Check its path first."));
            if (value) Registry.SetValue(Run,Name,Command);
            else if (old!=null) {
                using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true);
                key?.DeleteValue(Name,false);
            }
            if (AutoStart!=value) throw new IOException(Ui.Pick("登录启动项未保存。","Could not save the startup setting."));
        }
    }
    static int Last(string key,string original,int fallback)
    {
        if (Setting(key) is int n) return n;
        // Read only two settings from the previous NUC build. Do not import
        // old configuration, subscribe to changes or rewrite that file.
        try {
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),LegacyName,"config.json");
            if (File.Exists(path)) {
                using var data=JsonDocument.Parse(File.ReadAllText(path));
                if (data.RootElement.TryGetProperty(original,out var item) && item.TryGetInt32(out n)) return n;
            }
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) {}
        return fallback;
    }
    internal static int Profile {
        get => Last("Profile","performance_mode",-1);
        set => Registry.SetValue(Key,"Profile",value);
    }
    // The NUC runs on AC. External stores a bit mask, ATKStatus stores the mode ID.
    // A Windows or custom mode has no matching tile. Never send a command on read.
    internal static int? ArmouryProfile()
    {
        const string plugin=@"HKEY_LOCAL_MACHINE\SOFTWARE\ASUS\Armoury Crate Service\ThrottlePlugin";
        try {
            if (Registry.GetValue(plugin+@"\External","SelectedMode",null) is int mask)
                return mask switch { 2=>2, 4=>0, 8=>1, _=>-1 };
            if (Registry.GetValue(plugin+@"\ROG ATKStatus","ThrottleModeOnAC",null) is int mode)
                return mode switch { 1=>2, 2=>0, 3=>1, _=>-1 };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) {}
        return null;
    }
    internal static int Seconds {
        // Upgrade the previous 10-second preset without touching saved curves.
        get => Last("Seconds","nuc_fan_seconds",60) switch {10 or 15=>15,300=>300,_=>60};
        set => Registry.SetValue(Key,"Seconds",value);
    }
}

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        bool tray=args.Length==1 && args[0]=="--tray";
        if ((args.Length!=0 && !tray) || !Environment.UserInteractive) return;
        ApplicationConfiguration.Initialize();
        // Share the single-instance event with earlier NUC builds during upgrades.
        using var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\GHelperNUC.Compact.Open",out bool first);
        if (!first) { if (!tray) signal.Set(); return; }
        using var window=new PanelWindow();
        _=window.Handle;
        var registration=ThreadPool.RegisterWaitForSingleObject(signal,(_,_)=>{
            try {window.BeginInvoke(window.Reveal);}
            catch (InvalidOperationException) {}
        },null,Timeout.Infinite,false);
        try {
            if (!tray) window.Reveal();
            Application.Run();
        }
        finally {registration.Unregister(null);}
    }
}
