using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

// Built with the .NET Framework compiler and embedded in Setup only.
internal static class Portable
{
    static readonly List<string> Paths = new List<string>();

    static void Try(Action action)
    {
        try { action(); } catch (Exception) { /* individual discovery sources may be inaccessible */ }
    }

    static bool Local(string path)
    {
        return path.Length >= 3 && path[1] == ':' && path[2] == '\\' &&
            new DriveInfo(path.Substring(0, 3)).DriveType == DriveType.Fixed;
    }

    static void Add(string dir, bool registered = false)
    {
        if (String.IsNullOrEmpty(dir) || !Local(dir)) return;
        dir = Path.GetFullPath(dir).TrimEnd('\\');
        if (!File.Exists(Path.Combine(dir, "Tai.exe")) || !File.Exists(Path.Combine(dir, "Core.dll"))) return;
        if (!registered && !File.Exists(Path.Combine(dir, @"Data\data.db"))) return;
        if (!Paths.Exists(p => String.Equals(p, dir, StringComparison.OrdinalIgnoreCase))) Paths.Add(dir);
    }

    static void Command(string cmd)
    {
        if (String.IsNullOrEmpty(cmd)) return;
        cmd = Environment.ExpandEnvironmentVariables(cmd.Trim().TrimStart('"'));
        int end = cmd.IndexOf(@"\Tai.exe", StringComparison.OrdinalIgnoreCase);
        if (end > 0) Add(cmd.Substring(0, end));
    }

    static void RegistryPaths(string key, bool history)
    {
        using (var k = Registry.CurrentUser.OpenSubKey(key))
            if (k != null)
                foreach (string name in k.GetValueNames())
                    Try(() => Command(history ? name : k.GetValue(name) as string));
    }

    static void Scan(string root)
    {
        Try(() => {
            foreach (var dir in Directory.GetDirectories(root, "Tai*")) Try(() => Add(dir));
        });
    }

    static void Discover(string output)
    {
        Try(() => Add(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\Tai.Poki.Windows_is1", "InstallLocation", null) as string, true));
        foreach (var p in Process.GetProcessesByName("Tai"))
            using (p) Try(() => Command(p.MainModule.FileName));
        Try(() => {
            dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            scheduler.Connect();
            dynamic task = scheduler.GetFolder(@"\").GetTask("Tai task");
            Command((string)task.Definition.Actions[1].Path);
        });
        Try(() => RegistryPaths(@"Software\Microsoft\Windows\CurrentVersion\Run", false));
        Try(() => RegistryPaths(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store", true));
        Try(() => RegistryPaths(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", true));
        Scan(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
        foreach (var drive in DriveInfo.GetDrives())
            Try(() => {
                if (drive.DriveType != DriveType.Fixed) return;
                foreach (string folder in new[] { "", "Software", "Apps", "Tools", "Program Files", "Program Files (x86)" })
                    Scan(Path.Combine(drive.Name, folder));
            });
        using (var writer = new StreamWriter(output, false, new UTF8Encoding(true)))
            foreach (string dir in Paths)
            {
                var db = new FileInfo(Path.Combine(dir, @"Data\data.db"));
                writer.WriteLine(dir);
                writer.WriteLine("版本 " + FileVersionInfo.GetVersionInfo(Path.Combine(dir, "Tai.exe")).FileVersion +
                    (db.Exists ? String.Format("    数据库 {0:F2} MB", db.Length / 1048576.0) : "    尚无数据库"));
            }
    }

    static void CheckPath(string path)
    {
        if (!Local(path)) throw new IOException();
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            if (dir.Exists && (dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
    }

    static void Copy(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string item in Directory.GetFileSystemEntries(source))
        {
            var attr = File.GetAttributes(item);
            if ((attr & FileAttributes.ReparsePoint) != 0) throw new IOException();
            string dest = Path.Combine(target, Path.GetFileName(item));
            if ((attr & FileAttributes.Directory) != 0) Copy(item, dest);
            else File.Copy(item, dest, false);
        }
    }

    static void Migrate(string source, string target)
    {
        source = Path.GetFullPath(source).TrimEnd('\\') + "\\";
        target = Path.GetFullPath(target).TrimEnd('\\') + "\\";
        CheckPath(source);
        CheckPath(target);
        if (source.StartsWith(target, StringComparison.OrdinalIgnoreCase) ||
            target.StartsWith(source, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(source + @"Data\data.db") || !File.Exists(source + "Tai.exe") ||
            Directory.Exists(target) && Directory.GetFileSystemEntries(target).Length != 0)
            throw new IOException();
        string stage = target + ".tai-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(stage);
        try
        {
            foreach (string name in new[] { "Data", "AppIcons" })
            {
                CheckPath(source + name);
                if (Directory.Exists(source + name)) Copy(source + name, Path.Combine(stage, name));
            }
            if (Directory.Exists(stage + @"\AppIcons")) Directory.Move(stage + @"\AppIcons", target + "AppIcons");
            Directory.Move(stage + @"\Data", target + "Data");
        }
        finally { Directory.Delete(stage, true); }
    }

    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1) Discover(args[0]);
            else if (args.Length == 2) Migrate(args[0], args[1]);
            else return 2;
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
}
