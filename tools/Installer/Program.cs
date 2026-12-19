using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Principal;
using System.Text.RegularExpressions;
#if UPDATER
using System.Web.Script.Serialization;
#endif
using System.Windows.Forms;
using Microsoft.Win32;

namespace CattsInstaller
{
    /// <summary>
    /// Player installer / updater. Finds 7 Days to Die, removes the old
    /// CattsCraptasticModPack folder and unpacks the new one into Mods.
    /// Installer: the mod is embedded in the exe.
    /// Updater (built with UPDATER defined): downloads CattsCraptasticModPack.zip
    /// from the latest GitHub release, only when it is newer than what is installed.
    /// </summary>
    internal static class Program
    {
        const string ModName = "CattsCraptasticModPack";
        const string Repo = "retrospective-dev/7dicks";
        const string AssetName = ModName + ".zip";
        const string Marker = ".catts_release";
#if UPDATER
        const string Title = "Updater";
#else
        const string Title = "Installer";
#endif

        [STAThread]
        static int Main(string[] args)
        {
            Console.Title = "Catts Craptastic Mod Pack - " + Title;
            Say("Catts Craptastic Mod Pack " + Title.ToLowerInvariant(), ConsoleColor.Cyan);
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
                string releaseId = "";
#if UPDATER
                Say("Checking GitHub for the latest release...");
                var rel = LatestRelease();
                if (rel == null)
                    return Finish("No release with " + AssetName + " found on github.com/" + Repo + "/releases.", ConsoleColor.Red, 1);
                releaseId = rel.Value.tag + " " + rel.Value.id;
                string have = File.Exists(Path.Combine(dest, Marker)) ? File.ReadAllText(Path.Combine(dest, Marker)).Trim() : "";
                if (have == releaseId && File.Exists(Path.Combine(dest, ModName + ".dll")))
                    return Finish("You already have the latest version (" + rel.Value.tag + "). Nothing to do.", ConsoleColor.Green, 0);
                Say("New version: " + rel.Value.tag + (have.Length > 0 ? " (you have " + have.Split(' ')[0] + ")" : ""));
                Say("Downloading...");
                byte[] data;
                using (var wc = Web()) data = wc.DownloadData(rel.Value.url);
                Say("Downloaded " + (data.Length / 1024 / 1024.0).ToString("0.0") + " MB");
                Stream payload = new MemoryStream(data);
#else
                Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip");
#endif
                if (Directory.Exists(dest))
                {
                    Say("Removing the old version...");
                    Directory.Delete(dest, true);
                }

                Say("Installing...");
                int files = 0;
                using (var s = payload)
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
                if (releaseId.Length > 0) File.WriteAllText(Path.Combine(dest, Marker), releaseId);

                Say(files + " files installed to " + dest, ConsoleColor.Green);
                return Finish("Done! Start 7 Days to Die from Steam with EAC unticked, then join the server.", ConsoleColor.Green, 0);
            }
            catch (Exception ex)
            {
                return Finish("FAILED: " + ex.Message, ConsoleColor.Red, 1);
            }
        }

#if UPDATER
        // ------------------------------------------------------------- GitHub
        static WebClient Web()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "CattsCraptasticModPack-Updater";
            return wc;
        }

        /// <summary>Newest published release that has the mod zip attached.</summary>
        static (string tag, string id, string url)? LatestRelease()
        {
            string json;
            using (var wc = Web())
            {
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                json = wc.DownloadString((Environment.GetEnvironmentVariable("CATTS_API") ?? "https://api.github.com") +
                                         "/repos/" + Repo + "/releases?per_page=20");
            }
            var releases = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<List<Dictionary<string, object>>>(json);
            // Newest first; take the first published release with our zip attached.
            foreach (var r in releases)
            {
                if (r.TryGetValue("draft", out var d) && d is bool db && db) continue;
                if (!(r.TryGetValue("assets", out var al) && al is System.Collections.IEnumerable assets)) continue;
                foreach (var o in assets)
                {
                    if (!(o is Dictionary<string, object> a)) continue;
                    if (!string.Equals(a["name"] as string, AssetName, StringComparison.OrdinalIgnoreCase)) continue;
                    return (r["tag_name"] as string ?? "?", Convert.ToString(a["id"]), a["browser_download_url"] as string);
                }
            }
            return null;
        }
#endif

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
