using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace QueensDomainOneTouch
{
    /// <summary>화면에 그대로 보여 줄 수 있는 설치 중단 사유.</summary>
    public class SetupException : Exception
    {
        public SetupException(string message, Exception inner = null) : base(message, inner) { }
    }

    public class RemoteFile
    {
        public string Path, Url, Sha256, Version;
    }

    public static class Json
    {
        static JavaScriptSerializer New() => new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };
        public static object Parse(string text) => New().DeserializeObject(text.TrimStart('\uFEFF'));
        public static Dictionary<string, object> Object(byte[] utf8) => (Dictionary<string, object>)Parse(Encoding.UTF8.GetString(utf8));
        public static byte[] Bytes(object o) => new UTF8Encoding(false).GetBytes(New().Serialize(o));
        public static string Text(this Dictionary<string, object> d, string key) => d.TryGetValue(key, out var v) ? v?.ToString() : null;
        public static object[] Items(this Dictionary<string, object> d, string key) => d.TryGetValue(key, out var v) && v is object[] a ? a : new object[0];
        public static Dictionary<string, object> Map(this Dictionary<string, object> d, string key) =>
            d.TryGetValue(key, out var v) ? v as Dictionary<string, object> : null;
    }

    /// <summary>
    /// 한글패치와 코옵 모드를 각 제작자의 공식 저장소에서만 받는다. 이 프로그램에는 두 파일이 들어 있지 않다.
    /// </summary>
    public static class Sources
    {
        const string KoreanReleases = "https://api.github.com/repos/hangulpatchstudio/queens-domain/releases?per_page=50";
        const string KoreanDownload = "https://github.com/hangulpatchstudio/queens-domain/releases/download/";
        const string CoopManifest = "https://raw.githubusercontent.com/cranebeaker/queens-domain-coop/main/update/manifest.json";
        const string CoopDownload = "https://github.com/cranebeaker/queens-domain-coop/releases/download/";

        // GitHub API 를 쓸 수 없을 때(시간당 요청 제한 등) 받을 확인된 버전
        static readonly RemoteFile KoreanFallback = new RemoteFile
        {
            Version = "20261216",
            Url = KoreanDownload + "20261216/queens-domain-20261216-exe.zip",
            Sha256 = "aeb4bc895ea9c10399d2c8127d4fcd407ff58f8c4d5d12dc8d70fb782d0b8882",
        };

        static readonly HttpClient Http = CreateClient();

        static HttpClient CreateClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("QueensDomainOneTouch");
            return c;
        }

        public static async Task<RemoteFile> LatestKorean(Action<string> log)
        {
            try
            {
                var list = (object[])Json.Parse(Encoding.UTF8.GetString(await Download(KoreanReleases, null)));
                return PickKorean(list) ?? throw new SetupException("목록에서 설치 파일을 찾지 못했습니다.");
            }
            catch (Exception e) when (e is SetupException || e is ArgumentException || e is InvalidCastException || e is InvalidOperationException)
            {
                log($"한글패치 최신 버전을 확인하지 못해 {KoreanFallback.Version} 버전을 받습니다.");
                return KoreanFallback;
            }
        }

        /// <summary>올라온 순서가 버전 순서와 다르므로 태그 날짜가 가장 큰 배포를 고른다.</summary>
        public static RemoteFile PickKorean(object[] releases)
        {
            return releases.OfType<Dictionary<string, object>>()
                .Where(r => Regex.IsMatch(r.Text("tag_name") ?? "", @"^\d{8}(_\d{2})?$"))
                .Where(r => r.Text("draft") != "True" && r.Text("prerelease") != "True")
                .OrderByDescending(r => r.Text("tag_name"), StringComparer.Ordinal)
                .Select(r => r.Items("assets").OfType<Dictionary<string, object>>()
                    .Where(a => (a.Text("name") ?? "").EndsWith("-exe.zip", StringComparison.OrdinalIgnoreCase))
                    .Where(a => (a.Text("browser_download_url") ?? "").StartsWith(KoreanDownload, StringComparison.OrdinalIgnoreCase))
                    .Where(a => Regex.IsMatch(a.Text("digest") ?? "", "^sha256:[0-9a-f]{64}$"))
                    .Select(a => new RemoteFile
                    {
                        Version = r.Text("tag_name"),
                        Url = a.Text("browser_download_url"),
                        Sha256 = a.Text("digest").Substring(7),
                    }).FirstOrDefault())
                .FirstOrDefault(f => f != null);
        }

        /// <summary>모드가 스스로 업데이트할 때 쓰는 목록과 같은 파일을 읽는다.</summary>
        public static async Task<List<RemoteFile>> LatestCoop()
        {
            var man = Json.Object(await Download(CoopManifest, null));
            var files = man.Items("files").OfType<Dictionary<string, object>>().Select(f => new RemoteFile
            {
                Version = man.Text("version"),
                Path = f.Text("path"),
                Url = f.Text("github"),
                Sha256 = (f.Text("sha256") ?? "").ToLowerInvariant(),
            }).ToList();

            var ok = files.Any(f => f.Path == "xinput1_3.dll") && files.Any(f => f.Path == "KnightsDomain/KnightsDomain.dll")
                  && files.All(f => (f.Path == "xinput1_3.dll" || f.Path.StartsWith("KnightsDomain/", StringComparison.Ordinal))
                                 && (f.Url ?? "").StartsWith(CoopDownload, StringComparison.OrdinalIgnoreCase)
                                 && Regex.IsMatch(f.Sha256, "^[0-9a-f]{64}$"));
            if (!ok) throw new SetupException("코옵 모드의 배포 방식이 바뀌어 자동 설치할 수 없습니다. 이 프로그램의 새 버전을 확인해 주세요.");
            return files;
        }

        public static async Task<byte[]> Fetch(RemoteFile f, Action<double> progress)
        {
            var data = await Download(f.Url, progress);
            if (Hash(data) != f.Sha256)
                throw new SetupException("받은 파일이 공식 배포본과 다릅니다. 잠시 후 다시 시도해 주세요.\n" + f.Url);
            return data;
        }

        public static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(data).Select(b => b.ToString("x2")));
        }

        static async Task<byte[]> Download(string url, Action<double> progress)
        {
            for (var attempt = 1; ; attempt++)
            {
                try { return await DownloadOnce(url, progress); }
                catch (Exception e) when (e is HttpRequestException || e is IOException || e is OperationCanceledException || e is WebException)
                {
                    if (attempt == 3)
                        throw new SetupException("다운로드에 실패했습니다. 인터넷 연결을 확인하고 다시 시도해 주세요.\n" + url, e);
                    await Task.Delay(1000);
                }
            }
        }

        static async Task<byte[]> DownloadOnce(string url, Action<double> progress)
        {
            using (var res = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                if ((int)res.StatusCode >= 400 && (int)res.StatusCode < 500)
                    throw new SetupException($"서버가 다운로드를 거부했습니다 ({(int)res.StatusCode}).\n{url}");
                res.EnsureSuccessStatusCode();

                var total = res.Content.Headers.ContentLength ?? 0;
                using (var body = await res.Content.ReadAsStreamAsync())
                using (var buffer = new MemoryStream())
                {
                    var chunk = new byte[81920];
                    while (true)
                    {
                        // 연결이 멈춘 채로 계속 기다리지 않도록 읽을 때마다 제한 시간을 둔다
                        var read = body.ReadAsync(chunk, 0, chunk.Length);
                        if (await Task.WhenAny(read, Task.Delay(30000)) != read) throw new IOException("응답 없음");
                        var n = await read;
                        if (n == 0) break;
                        buffer.Write(chunk, 0, n);
                        if (total > 0) progress?.Invoke((double)buffer.Length / total);
                    }
                    if (total > 0 && buffer.Length != total) throw new IOException("다운로드가 중간에 끊겼습니다.");
                    return buffer.ToArray();
                }
            }
        }
    }
}
