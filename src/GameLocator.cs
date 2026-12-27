using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace QueensDomainOneTouch
{
    /// <summary>스팀 라이브러리에서 게임 폴더를 찾고, 직접 고른 경로를 게임 폴더로 맞춘다.</summary>
    public static class GameLocator
    {
        public const string AppId = "1799840";
        const string FolderName = "QueensDomain";

        public static bool IsGameFolder(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                return File.Exists(Path.Combine(dir, "QueensDomain.exe"))
                    && File.Exists(Path.Combine(dir, @"QueensDomain\Binaries\Win64\QueensDomain-Win64-Shipping.exe"))
                    && File.Exists(Path.Combine(dir, @"QueensDomain\Content\Paks\QueensDomain-WindowsNoEditor.pak"));
            }
            catch (ArgumentException) { return false; }
        }

        /// <summary>
        /// 게임 폴더의 안쪽(Win64 등)이나 바깥쪽(steamapps, 라이브러리)을 골라도 게임 폴더를 돌려준다. 못 찾으면 null.
        /// </summary>
        public static string Normalize(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            try
            {
                var start = Path.GetFullPath(input.Trim().Trim('"').Trim());
                if (File.Exists(start)) start = Path.GetDirectoryName(start);

                for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                    if (IsGameFolder(d.FullName)) return TrimSlash(d.FullName);

                foreach (var sub in new[] { "", "common", @"steamapps\common" })
                {
                    var dir = Path.Combine(start, sub, FolderName);
                    if (IsGameFolder(dir)) return TrimSlash(dir);
                }
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException
                                      || e is UnauthorizedAccessException || e is System.Security.SecurityException) { }
            return null;
        }

        public static string Find()
        {
            foreach (var library in Libraries())
            {
                try
                {
                    var name = InstallDir(Path.Combine(library, "steamapps", $"appmanifest_{AppId}.acf")) ?? FolderName;
                    var dir = Path.Combine(library, @"steamapps\common", name);
                    if (IsGameFolder(dir)) return TrimSlash(Path.GetFullPath(dir));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { }
            }
            return null;
        }

        /// <summary>스팀이 기록한 게임 빌드 번호. 스팀 설치가 아니면 null.</summary>
        public static string BuildId(string game)
        {
            try
            {
                var acf = Path.GetFullPath(Path.Combine(game, @"..\..", $"appmanifest_{AppId}.acf"));
                return File.Exists(acf) ? Value(File.ReadAllText(acf), "buildid") : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        static IEnumerable<string> Libraries()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var roots = new[]
            {
                ReadRegistry(RegistryHive.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
                ReadRegistry(RegistryHive.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
            }.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Replace('/', '\\')).ToList();

            foreach (var root in roots)
            {
                foreach (var vdf in new[] { @"steamapps\libraryfolders.vdf", @"config\libraryfolders.vdf" })
                    foreach (var path in LibraryPaths(Path.Combine(root, vdf)))
                        if (seen.Add(path)) yield return path;
                if (seen.Add(root)) yield return root;
            }

            // 레지스트리나 목록 파일이 없을 때를 위한 흔한 위치
            var common = new[]
            {
                "SteamLibrary", "Steam", @"Program Files (x86)\Steam", @"Program Files\Steam",
                @"Program Files\SteamLibrary", @"Games\SteamLibrary", @"Games\Steam",
            };
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                foreach (var c in common)
                {
                    var path = Path.Combine(drive.Name, c);
                    if (seen.Add(path)) yield return path;
                }
        }

        static List<string> LibraryPaths(string vdf)
        {
            var found = new List<string>();
            try
            {
                if (File.Exists(vdf))
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\""))
                        found.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            return found;
        }

        static string InstallDir(string acf) => File.Exists(acf) ? Value(File.ReadAllText(acf), "installdir") : null;

        static string Value(string text, string key)
        {
            var m = Regex.Match(text, "\"" + key + "\"\\s+\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        static string ReadRegistry(RegistryHive hive, string key, string name)
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry32))
                using (var k = root.OpenSubKey(key))
                    return k?.GetValue(name) as string;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException)
            {
                return null;
            }
        }

        static string TrimSlash(string p) => p.Length > 3 ? p.TrimEnd('\\') : p;
    }
}
