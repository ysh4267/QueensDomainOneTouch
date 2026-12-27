using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace QueensDomainOneTouch
{
    /// <summary>게임 폴더에 쓸 권한이 없어 관리자 권한으로 다시 실행해야 하는 경우.</summary>
    public class NeedAdminException : Exception { }

    public class KoreanPackage
    {
        public RemoteFile Source;
        public Dictionary<string, object> Manifest;
        public Dictionary<string, string> Hashes = new Dictionary<string, string>();
        public Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
    }

    /// <summary>
    /// 한글패치 설치 규칙은 공식 설치기(engine.py)와 같게 맞추고 같은 설치 기록을 남긴다.
    /// 그래서 공식 설치기로 제거하거나 업데이트할 수 있다.
    /// </summary>
    public class Installer
    {
        const string Win64 = "QueensDomain/Binaries/Win64/";
        const string Receipt = "_HPS_QueensDomain/installed.json";
        const string Settings = Win64 + "ue4ss/UE4SS-settings.ini";
        const string CoopProxy = Win64 + "xinput1_3.dll";
        const string CoopDll = Win64 + "KnightsDomain/KnightsDomain.dll";
        const string Ue4ss = Win64 + "ue4ss/UE4SS.dll";
        const string ShareRoot = Win64 + "ue4ss/Mods/";
        const string BackupRoot = "_OneTouch_backup";

        readonly string game;
        readonly Action<string> log;
        readonly Action<int> progress;

        public Installer(string game, Action<string> log, Action<int> progress)
        {
            this.game = Path.GetFullPath(game);
            this.log = log;
            this.progress = progress;
        }

        public static bool GameRunning()
        {
            var found = Process.GetProcessesByName("QueensDomain-Win64-Shipping");
            foreach (var p in found) p.Dispose();
            return found.Length > 0;
        }

        public async Task Run(bool korean, bool coop, bool share)
        {
            CheckReady();
            if (share && !((korean || File.Exists(Full(Ue4ss))) && (coop || File.Exists(Full(CoopDll)))))
                throw new SetupException("공유 애드온은 한글패치와 코옵 모드가 모두 있어야 동작합니다. 세 항목을 함께 체크해 주세요.");

            // 게임 폴더는 필요한 파일을 모두 받아 확인한 뒤에 한 번에 바꾼다
            KoreanPackage pack = null;
            if (korean)
            {
                var src = await Sources.LatestKorean(log);
                var installed = ReadReceipt()?.Text("version");
                if (installed != null && string.CompareOrdinal(installed, src.Version) > 0)
                    log($"한글패치 {installed} 버전이 이미 있습니다(받을 수 있는 버전 {src.Version}보다 새것). 그대로 둡니다.");
                else
                {
                    log($"한글패치 {src.Version} 다운로드 중...");
                    pack = OpenKorean(src, await Sources.Fetch(src, p => progress((int)(p * (coop ? 75 : 90)))));
                }
            }

            var mods = new List<KeyValuePair<RemoteFile, byte[]>>();
            if (coop)
            {
                var list = await Sources.LatestCoop();
                log($"코옵 모드 {list[0].Version} 다운로드 중...");
                for (var i = 0; i < list.Count; i++)
                {
                    var from = pack != null ? 75 : 0;
                    var step = (90.0 - from) / list.Count;
                    var done = i;
                    mods.Add(new KeyValuePair<RemoteFile, byte[]>(list[i],
                        await Sources.Fetch(list[i], p => progress((int)(from + step * (done + p))))));
                }
            }

            progress(90);
            CheckReady();   // 받는 동안 게임을 켰을 수 있다
            log("게임 폴더에 설치 중...");
            Install(pack, mods, share ? ShareFiles() : null);
            progress(100);
        }

        void CheckReady()
        {
            if (!GameLocator.IsGameFolder(game)) throw new SetupException("게임 폴더가 아닙니다. QueensDomain.exe가 있는 폴더를 골라 주세요.");
            if (GameRunning()) throw new SetupException("게임이 실행 중입니다. 게임을 완전히 종료한 뒤 다시 눌러 주세요.");
            var probe = Full(Win64 + ".onetouch-" + Guid.NewGuid().ToString("N"));
            try { using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16, FileOptions.DeleteOnClose)) { } }
            catch (UnauthorizedAccessException) { throw new NeedAdminException(); }
        }

        public static KoreanPackage OpenKorean(RemoteFile src, byte[] zipBytes)
        {
            try
            {
                using (var zip = new ZipArchive(new MemoryStream(zipBytes), ZipArchiveMode.Read, false, Encoding.UTF8))
                {
                    var outer = Json.Object(Read(zip, "manifest.json"));
                    var payload = Read(zip, "payload.zip");
                    if (outer.Text("strategy") != "additive-ue4" || outer.Text("steam_appid") != GameLocator.AppId)
                        throw new SetupException("한글패치의 설치 방식이 바뀌어 자동 설치할 수 없습니다. 공식 설치기를 써 주세요.");
                    if (Sources.Hash(payload) != outer.Text("payload_sha256"))
                        throw new SetupException("한글패치 설치 자료가 손상되었습니다.");

                    using (var inner = new ZipArchive(new MemoryStream(payload), ZipArchiveMode.Read, false, Encoding.UTF8))
                    {
                        var pack = new KoreanPackage { Source = src, Manifest = Json.Object(Read(inner, "manifest.json")) };
                        foreach (var kv in pack.Manifest.Map("files"))
                        {
                            var data = Read(inner, kv.Key);
                            if (Sources.Hash(data) != (string)kv.Value) throw new SetupException("한글패치 설치 자료가 손상되었습니다: " + kv.Key);
                            pack.Hashes[kv.Key] = (string)kv.Value;
                            pack.Files[kv.Key] = data;
                        }
                        return pack;
                    }
                }
            }
            catch (Exception e) when (e is InvalidDataException || e is NullReferenceException || e is InvalidCastException || e is ArgumentException)
            {
                throw new SetupException("한글패치 파일의 구성이 바뀌어 자동 설치할 수 없습니다. 공식 설치기를 써 주세요.", e);
            }
        }

        static byte[] Read(ZipArchive zip, string name)
        {
            var entry = zip.GetEntry(name) ?? throw new SetupException("한글패치 파일의 구성이 바뀌어 자동 설치할 수 없습니다. 공식 설치기를 써 주세요.");
            using (var s = entry.Open())
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }

        /// <summary>이 저장소에서 만든 공유 애드온. 프로그램 안에 들어 있다.</summary>
        public static Dictionary<string, byte[]> ShareFiles()
        {
            var files = new Dictionary<string, byte[]>();
            var asm = typeof(Installer).Assembly;
            foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("QDCoopShare/", StringComparison.Ordinal)))
                using (var s = asm.GetManifestResourceStream(name))
                using (var m = new MemoryStream())
                {
                    s.CopyTo(m);
                    files[ShareRoot + name] = m.ToArray();
                }
            return files;
        }

        /// <summary>바꿀 내용을 모두 정한 다음 적용한다. 충돌이 있으면 아무것도 바꾸기 전에 멈춘다.</summary>
        public void Install(KoreanPackage korean, IReadOnlyList<KeyValuePair<RemoteFile, byte[]>> mods, Dictionary<string, byte[]> share)
        {
            var changes = new Dictionary<string, byte[]>();   // 값이 null 이면 삭제
            var backups = new List<string>();
            var receipt = ReadReceipt();
            var old = receipt?.Map("files")?.ToDictionary(k => k.Key, k => k.Value as string) ?? new Dictionary<string, string>();

            var coopAfter = mods.Count > 0 || (File.Exists(Full(CoopProxy)) && File.Exists(Full(CoopDll)));

            foreach (var m in mods)
            {
                var rel = Win64 + m.Key.Path;
                if (rel == CoopProxy && File.Exists(Full(rel)) && !File.Exists(Full(CoopDll)) && HashOf(rel) != m.Key.Sha256)
                    throw new SetupException("다른 모드가 쓰는 xinput1_3.dll이 이미 있어 설치를 멈췄습니다. 그 모드를 먼저 제거해 주세요.\n" + Full(rel));
                if (HashOf(rel) != m.Key.Sha256) changes[rel] = m.Value;
            }

            if (korean != null)
            {
                foreach (var dll in new[] { Win64 + "UE4SS.dll", Win64 + "ue4ss/UE4SS.dll" })
                    if (File.Exists(Full(dll)) && !old.ContainsKey(dll))
                        throw new SetupException("한글패치가 아닌 UE4SS가 이미 설치되어 있어 멈췄습니다. 기존 UE4SS를 먼저 제거해 주세요.\n" + Full(dll));

                var owned = new Dictionary<string, object>();
                foreach (var kv in korean.Files)
                {
                    var rel = kv.Key;
                    var data = kv.Value;
                    var hash = korean.Hashes[rel];
                    var current = HashOf(rel);
                    old.TryGetValue(rel, out var previous);

                    if (rel == Settings)
                    {
                        if (coopAfter) data = DisableConflictingHook(data);
                        if (current != null && current != hash && current != previous && !SameExceptHook(File.ReadAllBytes(Full(rel)), kv.Value))
                            backups.Add(rel);
                        hash = Sources.Hash(data);
                    }
                    else if (current != null && current != hash && current != previous)
                        throw new SetupException("다른 패치가 바꾼 파일이 있어 설치를 멈췄습니다. 다른 한글패치나 모드를 먼저 제거해 주세요.\n" + Full(rel));

                    // 이미 있던 똑같은 파일은 이 패치의 것으로 기록하지 않는다(제거할 때 지우지 않도록)
                    if (current == null || previous != null || rel == Settings) owned[rel] = hash;
                    if (current != hash) changes[rel] = data;
                }

                foreach (var kv in old)
                    if (!korean.Files.ContainsKey(kv.Key) && HashOf(kv.Key) == kv.Value) changes[kv.Key] = null;

                changes[Receipt] = Json.Bytes(new Dictionary<string, object>
                {
                    ["version"] = korean.Manifest.Text("version"),
                    ["tr_round"] = korean.Manifest["tr_round"],
                    ["images"] = korean.Manifest["images"],
                    ["files"] = owned,
                    ["original_assets_modified"] = false,
                });
                WarnIfBuildDiffers(korean);
            }
            else if (coopAfter && File.Exists(Full(Settings)))
            {
                var now = File.ReadAllBytes(Full(Settings));
                if (old.ContainsKey(Settings))
                {
                    var fixedIni = DisableConflictingHook(now);
                    var hash = Sources.Hash(fixedIni);
                    if (Sources.Hash(now) != hash) changes[Settings] = fixedIni;
                    if (old[Settings] != hash)
                    {
                        receipt.Map("files")[Settings] = hash;
                        changes[Receipt] = Json.Bytes(receipt);
                    }
                }
                else if (Sources.Hash(DisableConflictingHook(now)) != Sources.Hash(now))
                    log("주의: 따로 설치한 UE4SS가 있습니다. 코옵에서 적 동기화가 안 되면 UE4SS-settings.ini의 HookProcessLocalScriptFunction을 0으로 바꿔 주세요.");
            }

            if (share != null)
                foreach (var kv in share)
                    if (HashOf(kv.Key) != Sources.Hash(kv.Value)) changes[kv.Key] = kv.Value;

            if (backups.Count > 0)
            {
                var dir = BackupRoot + "/" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "/";
                foreach (var rel in backups) changes[dir + rel] = File.ReadAllBytes(Full(rel));
                log("직접 고친 UE4SS-settings.ini를 백업했습니다: " + Full(dir + Settings));
            }

            Apply(changes);

            if (korean != null) log($"한글패치 {korean.Source.Version} 설치 완료");
            if (mods.Count > 0) log($"코옵 모드 {mods[0].Key.Version} 설치 완료");
            if (share != null) log("공유 애드온 설치 완료");
            if (coopAfter && File.Exists(Full(Settings)) && (korean != null || old.ContainsKey(Settings)))
                log("한글패치와 코옵 모드의 충돌 방지 설정 완료");
        }

        /// <summary>
        /// 한글패치의 UE4SS가 ProcessLocalScriptFunction을 먼저 후킹하면 코옵 모드가 이 함수를 찾지 못해
        /// 적 동기화가 빠진다. 한글 표시에는 필요 없는 후킹이라 끈다.
        /// </summary>
        public static byte[] DisableConflictingHook(byte[] ini) => SetHook(ini, "0");

        static bool SameExceptHook(byte[] a, byte[] b) => Sources.Hash(SetHook(a, "0")) == Sources.Hash(SetHook(b, "0"));

        static byte[] SetHook(byte[] ini, string value)
        {
            // 다른 내용은 한 바이트도 바뀌지 않도록 Latin-1 로 읽고 쓴다
            var latin1 = Encoding.GetEncoding(28591);
            var text = latin1.GetString(ini);
            const string key = "HookProcessLocalScriptFunction";
            var line = new Regex(@"^([ \t]*" + key + @"[ \t]*=[ \t]*)[^\r\n]*", RegexOptions.Multiline);
            if (line.IsMatch(text)) text = line.Replace(text, "${1}" + value);
            else
            {
                var section = new Regex(@"^[ \t]*\[Hooks\][^\r\n]*", RegexOptions.Multiline);
                text = section.IsMatch(text)
                    ? section.Replace(text, "$0\r\n" + key + " = " + value, 1)
                    : text + "\r\n[Hooks]\r\n" + key + " = " + value + "\r\n";
            }
            return latin1.GetBytes(text);
        }

        void WarnIfBuildDiffers(KoreanPackage korean)
        {
            var target = korean.Manifest.Map("text_update")?.Text("game_build");
            var actual = GameLocator.BuildId(game);
            if (target != null && actual != null && target != actual)
                log($"참고: 한글패치는 게임 빌드 {target} 기준이고 설치된 게임은 {actual}입니다. 일부가 영어로 나올 수 있습니다.");
        }

        Dictionary<string, object> ReadReceipt()
        {
            if (!File.Exists(Full(Receipt))) return null;
            try
            {
                var r = Json.Object(File.ReadAllBytes(Full(Receipt)));
                foreach (var rel in r.Map("files").Keys) Full(rel);
                return r;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidCastException || e is NullReferenceException || e is InvalidOperationException)
            {
                throw new SetupException("기존 한글패치의 설치 기록이 손상되었습니다. 공식 설치기로 한글패치를 다시 설치한 뒤 시도해 주세요.\n" + Full(Receipt), e);
            }
        }

        /// <summary>게임 폴더 기준 상대 경로를 실제 경로로 바꾼다. 게임 폴더 밖을 가리키면 거부한다.</summary>
        string Full(string rel)
        {
            var parts = rel.Split('/');
            var allowed = new[] { "QueensDomain", "_HPS_QueensDomain", BackupRoot };
            if (parts.Length < 2 || !allowed.Contains(parts[0]) || rel.Contains("\\") || rel.Contains(":")
                || parts.Any(p => p.Trim(' ', '.').Length == 0))
                throw new SetupException("허용하지 않는 설치 경로입니다: " + rel);
            return Path.Combine(game, Path.Combine(parts));
        }

        string HashOf(string rel) => File.Exists(Full(rel)) ? Sources.Hash(File.ReadAllBytes(Full(rel))) : null;

        /// <summary>전부 적용하거나, 중간에 실패하면 모두 원래대로 되돌린다.</summary>
        void Apply(Dictionary<string, byte[]> changes)
        {
            var undo = new Stack<KeyValuePair<string, byte[]>>();
            try
            {
                foreach (var c in changes)
                {
                    var path = Full(c.Key);
                    undo.Push(new KeyValuePair<string, byte[]>(path, File.Exists(path) ? File.ReadAllBytes(path) : null));
                    Write(path, c.Value);
                }
                foreach (var c in changes)
                    if (HashOf(c.Key) != (c.Value == null ? null : Sources.Hash(c.Value)))
                        throw new IOException("설치한 파일이 바로 바뀌거나 사라졌습니다. 백신이 막았는지 확인해 주세요.\n" + Full(c.Key));
            }
            catch (Exception e)
            {
                var failed = new List<string>();
                foreach (var u in undo)
                {
                    try { Write(u.Key, u.Value); }
                    catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { failed.Add(u.Key); }
                }
                var tail = failed.Count == 0 ? "\n\n바꾼 파일은 모두 원래대로 되돌렸습니다."
                    : "\n\n되돌리지 못한 파일:\n" + string.Join("\n", failed);
                throw new SetupException("설치하지 못했습니다. " + e.Message.Trim() + tail, e);
            }
        }

        static void Write(string path, byte[] data)
        {
            if (data == null)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".onetouch-tmp";
            try
            {
                File.WriteAllBytes(tmp, data);
                if (File.Exists(path)) File.Replace(tmp, path, null, true);
                else File.Move(tmp, path);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }
    }
}
