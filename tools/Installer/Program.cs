using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CattsInstaller
{
    /// <summary>
    /// Player installer: finds 7 Days to Die, closes nothing, removes the old
    /// CattsCraptasticModPack folder and unpacks the embedded one into Mods.
    /// </summary>
    internal static class Program
    {
        const string ModName = "CattsCraptasticModPack";

        [STAThread]
        static int Main(string[] args)
        {
            Console.Title = "Catts Craptastic Mod Pack - Installer";
            Say("Catts Craptastic Mod Pack installer", ConsoleColor.Cyan);
            Say("");
            try
            {
                string game = args.Length > 0 && IsGameDir(args[0]) ? args[0] : FindGame();
                if (game == null) return Finish("No game folder selected - nothing installed.", ConsoleColor.Red, 1);
                Say("Game: " + game);

                while (Process.GetProcesses().Any(p => p.ProcessName.StartsWith("7DaysToDie", StringComparison.OrdinalIgnoreCase)))
                {
                    Say("7 Days to Die is running. Close the game, then press Enter.", ConsoleColor.Yellow);
                    Console.ReadLine();
                }

                string mods = Path.Combine(game, "Mods");
                if (!CanWrite(mods))
                {
                    if (IsAdmin()) return Finish("Windows won't allow writing to " + mods, ConsoleColor.Red, 1);
                    Say("The game folder needs admin rights - click Yes on the Windows prompt.", ConsoleColor.Yellow);
                    try
                    {
                        Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, Quote(game))
                        { Verb = "runas", UseShellExecute = true });
                        return 0;
                    }
                    catch
                    {
                        return Finish("Admin permission was refused - nothing installed.", ConsoleColor.Red, 1);
                    }
                }

                string dest = Path.Combine(mods, ModName);
                if (Directory.Exists(dest))
                {
                    Say("Removing the old version...");
                    Directory.Delete(dest, true);
                }

                Say("Installing...");
                int files = 0;
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    string root = Path.GetFullPath(mods) + Path.DirectorySeparatorChar;
                    foreach (var e in zip.Entries)
                    {
                        string target = Path.GetFullPath(Path.Combine(mods, e.FullName));
                        if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // stay inside Mods
                        if (string.IsNullOrEmpty(e.Name)) { Directory.CreateDirectory(target); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        e.ExtractToFile(target, true);
                        files++;
                    }
                }
                if (!File.Exists(Path.Combine(dest, ModName + ".dll")))
                    return Finish("Install looks incomplete (DLL missing).", ConsoleColor.Red, 1);

                Say(files + " files installed to " + dest, ConsoleColor.Green);
                return Finish("Done! Start 7 Days to Die from Steam with EAC unticked, then join the server.", ConsoleColor.Green, 0);
            }
            catch (Exception ex)
            {
                return Finish("FAILED: " + ex.Message, ConsoleColor.Red, 1);
            }
        }

        // ------------------------------------------------------------- game lookup
        static string FindGame()
        {
            var roots = new List<string>();
            foreach (var (hive, key, val) in new[]
            {
                (Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
                (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                (Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
            })
            {
                try
                {
                    using (var k = hive.OpenSubKey(key))
                        if (k?.GetValue(val) is string p) roots.Add(p.Replace('/', '\\'));
                }
                catch { }
            }
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));

            var candidates = new List<string>();
            foreach (var r in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                candidates.Add(Path.Combine(r, @"steamapps\common\7 Days To Die"));
                string vdf = Path.Combine(r, @"steamapps\libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    candidates.Add(Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), @"steamapps\common\7 Days To Die"));
            }
            var found = candidates.FirstOrDefault(IsGameDir);
            if (found != null) return found;

            Say("Couldn't find the game automatically - pick its folder in the window that opens.", ConsoleColor.Yellow);
            using (var dlg = new FolderBrowserDialog { Description = "Select your 7 Days To Die folder (the one with 7DaysToDie.exe)" })
            {
                while (dlg.ShowDialog() == DialogResult.OK)
                {
                    if (IsGameDir(dlg.SelectedPath)) return dlg.SelectedPath;
                    MessageBox.Show("That isn't the 7 Days to Die folder. Pick the folder that contains 7DaysToDie.exe.",
                        "Catts Craptastic Mod Pack");
                }
            }
            return null;
        }

        static bool IsGameDir(string d) =>
            !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(Path.Combine(d, "Data"), Path.Combine("Config", "quests.xml")));

        // ------------------------------------------------------------- helpers
        static bool CanWrite(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string t = Path.Combine(dir, ".catts_write_test");
                File.WriteAllText(t, "x");
                File.Delete(t);
                return true;
            }
            catch { return false; }
        }

        static bool IsAdmin() =>
            new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        static string Quote(string s) => "\"" + s.TrimEnd('\\') + "\"";

        static void Say(string text, ConsoleColor color = ConsoleColor.Gray)
        {
            Console.ForegroundColor = color;
            Console.WriteLine(text);
            Console.ResetColor();
        }

        static int Finish(string text, ConsoleColor color, int code)
        {
            Say("");
            Say(text, color);
            Say("");
            Say("Press Enter to close.");
            Console.ReadLine();
            return code;
        }
    }
}
