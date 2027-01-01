using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AshbyApp
{
    internal sealed class CfManifestSource
    {
        public string type = "http";
        public string url = "";
        public string shareUrl = "";
        public string pwd = "";
        public string file = "";
    }

    internal sealed class CfPoolState
    {
        public string selectedSub = "";
        public Dictionary<string, string> accountNames = new Dictionary<string, string>();
        public List<CfManifestSource> manifestSources = new List<CfManifestSource>();
        public string cloudLastSync = "";
        public int cloudLastUsedRoute = 0;
    }

    internal sealed class CfCloudToken
    {
        public string name = "";
        public string sub = "";
        public string token = "";
        public long exp = 0;
        public string fetchedAt = "";
    }

    internal sealed class CfCloudCache
    {
        public List<CfCloudToken> items = new List<CfCloudToken>();
    }

    internal sealed class CfLocalToken
    {
        public string name = "";
        public string sub = "";
        public string token = "";
        public long exp = 0;
        public string importedAt = "";
    }

    internal sealed class CfLocalStore
    {
        public List<CfLocalToken> items = new List<CfLocalToken>();
    }

    internal sealed class CfManifestAccount
    {
        public string id = "";
        public string name = "";
        public List<CfManifestSource> sources = new List<CfManifestSource>();
    }

    internal sealed class CfPendingImport
    {
        public string sub = "";
        public string name = "";
        public string token = "";
        public long exp = 0;
        public string fileName = "";
    }

    internal sealed class CfTokenChoice
    {
        public string sub = "";
        public string name = "";
        public string token = "";
        public long exp = 0;
        public string source = "cloud";
        public bool hasLocal = false;
        public bool hasCloud = false;
    }

    internal static class CfAccountManager
    {
        internal const string DllFileName = "cf_account_switch.dll";
        private const string DllConfigName = "cf-account-switch.json";
        private const int MaxSmallFileBytes = 262144;
        private const int TokenMaxBytes = 65536;
        private static readonly string[] BuiltinCloudManifestUrls = new string[]
        {
            "https://gh-proxy.com/https://raw.githubusercontent.com/ASH-Prime/ashby-cloud/main/manifest.json",
            "https://gh-proxy.org/https://raw.githubusercontent.com/ASH-Prime/ashby-cloud/main/manifest.json",
            "https://raw.githubusercontent.com/ASH-Prime/ashby-cloud/main/manifest.json"
        };
        private static readonly object Sync = new object();
        private static readonly List<CfPendingImport> pendingImports = new List<CfPendingImport>();
#if !ASHBY_DLL_PROXY
        private static CfLocalAuthProxy activeProxy;
#endif
        private static string lastCloudMessage = "";
        private static volatile bool sharedSessionActive;

        private static string StoreDir
        {
            get
            {
                string d = Path.Combine(AppPaths.DataDir, "cf_accounts");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        private static string StateFile { get { return Path.Combine(StoreDir, "pool_state.json"); } }
        private static string ImportsFile { get { return Path.Combine(StoreDir, "imports.dat"); } }
        private static string CloudCacheFile { get { return Path.Combine(StoreDir, "cloud_cache.dat"); } }

        private static long NowUnix()
        {
            return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        private static string NowText()
        {
            return DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        private static string ExpText(long exp)
        {
            if (exp <= 0) return "\u672a\u77e5";
            try { return DateTimeOffset.FromUnixTimeSeconds(exp).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); }
            catch { return "\u672a\u77e5"; }
        }

        private static string MaskSub(string sub)
        {
            string s = (sub ?? "").Trim();
            if (s.Length <= 4) return string.IsNullOrEmpty(s) ? "\u672a\u77e5\u8d26\u53f7" : s;
            return "****" + s.Substring(s.Length - 4);
        }

        private static string KeyOfSub(string sub)
        {
            try
            {
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes((sub ?? "").Trim()));
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return Math.Abs((sub ?? "").GetHashCode()).ToString("x8"); }
        }

        private static string StripBomText(byte[] bytes)
        {
            if (bytes == null) return "";
            int off = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            return Encoding.UTF8.GetString(bytes, off, bytes.Length - off);
        }

        private static byte[] Protect(byte[] data)
        {
            return ProtectedData.Protect(data, Encoding.UTF8.GetBytes("ARKSA-CF-Pool-V1"), DataProtectionScope.CurrentUser);
        }

        private static byte[] Unprotect(byte[] data)
        {
            try { return ProtectedData.Unprotect(data, Encoding.UTF8.GetBytes("ARKSA-CF-Pool-V1"), DataProtectionScope.CurrentUser); }
            catch { return data; }
        }

        private static T LoadJson<T>(string path) where T : new()
        {
            try
            {
                if (!File.Exists(path)) return new T();
                string text = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(text.Trim())) return new T();
                T obj = new JavaScriptSerializer().Deserialize<T>(text);
                if (obj == null) return new T();
                return obj;
            }
            catch { return new T(); }
        }

        private static T LoadProtected<T>(string path) where T : new()
        {
            try
            {
                if (!File.Exists(path)) return new T();
                byte[] raw = Unprotect(File.ReadAllBytes(path));
                if (raw == null || raw.Length == 0) return new T();
                string text = StripBomText(raw);
                T obj = new JavaScriptSerializer().Deserialize<T>(text);
                if (obj == null) return new T();
                return obj;
            }
            catch { return new T(); }
        }

        private static void SaveAtomic(string path, byte[] data)
        {
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Copy(tmp, path, true);
            try { File.Delete(tmp); } catch { }
        }

        private static void SaveJson<T>(string path, T obj)
        {
            string text = new JavaScriptSerializer().Serialize(obj);
            SaveAtomic(path, new UTF8Encoding(false).GetBytes(text));
        }

        private static void SaveProtected<T>(string path, T obj)
        {
            string text = new JavaScriptSerializer().Serialize(obj);
            SaveAtomic(path, Protect(new UTF8Encoding(false).GetBytes(text)));
        }

        private static CfPoolState LoadState() { return LoadJson<CfPoolState>(StateFile); }
        private static CfLocalStore LoadImports() { return LoadProtected<CfLocalStore>(ImportsFile); }
        private static CfCloudCache LoadCloudCache() { return LoadProtected<CfCloudCache>(CloudCacheFile); }

        private static string DictStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return Convert.ToString(d[key], CultureInfo.InvariantCulture).Trim();
        }

        internal static bool TryDecodeJwt(string token, out string sub, out long exp)
        {
            sub = "";
            exp = 0;
            try
            {
                string t = (token ?? "").Trim();
                if (t.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) t = t.Substring(7).Trim();
                string[] parts = t.Split('.');
                if (parts.Length < 2) return false;
                string p = parts[1].Replace('-', '+').Replace('_', '/');
                while (p.Length % 4 != 0) p += "=";
                byte[] bytes = Convert.FromBase64String(p);
                Dictionary<string, object> obj = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(bytes));
                if (obj == null) return false;
                if (!obj.ContainsKey("sub") || !obj.ContainsKey("exp")) return false;
                sub = Convert.ToString(obj["sub"], CultureInfo.InvariantCulture).Trim();
                exp = Convert.ToInt64(obj["exp"], CultureInfo.InvariantCulture);
                return sub.Length > 0 && exp > 0;
            }
            catch { return false; }
        }

        private static bool TryParseTokenFile(byte[] bytes, out string token)
        {
            token = "";
            try
            {
                string text = StripBomText(bytes).Trim();
                if (text.Length == 0) return false;
                Dictionary<string, object> obj = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
                if (obj == null) return false;
                token = DictStr(obj, "authToken");
                return token.Length > 0;
            }
            catch { return false; }
        }

        private static byte[] HttpGetBytes(string url, int maxBytes, int timeoutMs)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) throw new Exception("\u5730\u5740\u683c\u5f0f\u65e0\u6548");
            if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))
                throw new Exception("\u4e91\u7aef\u5730\u5740\u5fc5\u987b\u662f HTTPS \u76f4\u94fe");
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(uri);
            req.Method = "GET";
            req.UserAgent = LanzouCloud.UserAgent;
            req.Accept = "application/json, text/plain, */*";
            req.AllowAutoRedirect = true;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            try { req.Headers["Cache-Control"] = "no-cache"; req.Headers["Pragma"] = "no-cache"; } catch { }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[8192];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    ms.Write(buf, 0, n);
                    if (ms.Length > maxBytes) throw new Exception("\u6587\u4ef6\u8d85\u8fc7\u5927\u5c0f\u9650\u5236\uff08" + maxBytes + " \u5b57\u8282\uff09");
                }
                return ms.ToArray();
            }
        }

        private static byte[] FetchSourceBytes(CfManifestSource src, int maxBytes)
        {
            if (src == null) throw new Exception("\u6765\u6e90\u4e3a\u7a7a");
            string type = (src.type ?? "http").Trim().ToLowerInvariant();
            if (type == "http")
            {
                if (string.IsNullOrEmpty(src.url)) throw new Exception("HTTP \u6765\u6e90\u7f3a\u5c11 url");
                return HttpGetBytes(src.url, maxBytes, 10000);
            }
            if (type == "lanzou" || type == "ilanzou" || type == "feijipan")
            {
                if (string.IsNullOrEmpty(src.shareUrl)) throw new Exception("\u7f51\u76d8\u6765\u6e90\u7f3a\u5c11\u5206\u4eab\u94fe\u63a5");
                if (string.IsNullOrEmpty(src.file)) throw new Exception("\u7f51\u76d8\u6765\u6e90\u7f3a\u5c11\u6587\u4ef6\u540d");
                List<CloudFile> list;
                if (type == "lanzou") list = LanzouCloud.ListFiles(src.shareUrl, src.pwd ?? "");
                else list = PanShareCloud.ListFiles(type, src.shareUrl, src.pwd ?? "");
                CloudFile hit = null;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null && string.Equals((list[i].Name ?? "").Trim(), src.file.Trim(), StringComparison.OrdinalIgnoreCase)) { hit = list[i]; break; }
                }
                if (hit == null) throw new Exception("\u5206\u4eab\u4e2d\u627e\u4e0d\u5230\u6587\u4ef6\uff1a" + src.file);
                if (type == "lanzou") return LanzouCloud.DownloadSmallFile(src.shareUrl, src.pwd ?? "", hit.Id, hit.Name, maxBytes);
                return PanShareCloud.DownloadSmallFile(type, src.shareUrl, src.pwd ?? "", hit.Id, hit.Name, maxBytes);
            }
            throw new Exception("\u4e0d\u652f\u6301\u7684\u6765\u6e90\u7c7b\u578b\uff1a" + type);
        }

        private static List<CfManifestSource> ParseSourceLines(string text, out string error)
        {
            error = "";
            List<CfManifestSource> list = new List<CfManifestSource>();
            string[] lines = (text ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (list.Count >= 8) { error = "\u4e91\u7aef\u6e05\u5355\u5730\u5740\u6700\u591a 8 \u4e2a"; return null; }
                if (line.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || line.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    CfManifestSource s = new CfManifestSource();
                    s.type = "http"; s.url = line;
                    list.Add(s);
                    continue;
                }
                string[] parts = line.Split(new char[] { '|' }, 4);
                if (parts.Length != 4)
                {
                    error = "\u7b2c " + (i + 1) + " \u884c\u683c\u5f0f\u65e0\u6548\uff0c\u5e94\u4e3a https \u76f4\u94fe\uff0c\u6216 lanzou|\u5206\u4eab\u94fe\u63a5|\u5bc6\u7801|\u6587\u4ef6\u540d";
                    return null;
                }
                string type = parts[0].Trim().ToLowerInvariant();
                if (type != "lanzou" && type != "ilanzou" && type != "feijipan")
                {
                    error = "\u7b2c " + (i + 1) + " \u884c\u6765\u6e90\u7c7b\u578b\u4e0d\u652f\u6301\uff1a" + parts[0].Trim();
                    return null;
                }
                string shareUrl = parts[1].Trim();
                if (!shareUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !shareUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    error = "\u7b2c " + (i + 1) + " \u884c\u5206\u4eab\u94fe\u63a5\u65e0\u6548";
                    return null;
                }
                string file = parts[3].Trim();
                if (file.Length == 0) { error = "\u7b2c " + (i + 1) + " \u884c\u7f3a\u5c11\u6587\u4ef6\u540d"; return null; }
                CfManifestSource item = new CfManifestSource();
                item.type = type; item.shareUrl = shareUrl; item.pwd = parts[2].Trim(); item.file = file;
                list.Add(item);
            }
            return list;
        }

        private static string ShareSourceText(CfManifestSource src)
        {
            if (src == null) return "";
            string type = (src.type ?? "http").Trim().ToLowerInvariant();
            string raw = type == "http" ? (src.url ?? "") : (src.shareUrl ?? "");
            Uri uri;
            if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out uri)) return "";
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return "";
            string host = (uri.Host ?? "").Trim().ToLowerInvariant();
            if (host.Length == 0) return "";
            return type + " | " + host;
        }

        private static List<CfManifestSource> BuiltinManifestSources()
        {
            List<CfManifestSource> list = new List<CfManifestSource>();
            for (int i = 0; i < BuiltinCloudManifestUrls.Length; i++)
            {
                CfManifestSource s = new CfManifestSource();
                s.type = "http";
                s.url = BuiltinCloudManifestUrls[i];
                list.Add(s);
            }
            return list;
        }

        private static List<CfManifestSource> EffectiveManifestSources(CfPoolState state)
        {
            if (state != null && state.manifestSources != null && state.manifestSources.Count > 0) return state.manifestSources;
            return BuiltinManifestSources();
        }

        private static string ShareSourceForState(CfPoolState state)
        {
            if (state == null) return "";
            List<CfManifestSource> sources = EffectiveManifestSources(state);
            int idx = state.cloudLastUsedRoute - 1;
            if (idx < 0 || idx >= sources.Count) return "";
            return ShareSourceText(sources[idx]);
        }

        private static string FormatSourceLines(List<CfManifestSource> sources)
        {
            if (sources == null || sources.Count == 0) return "";
            List<string> lines = new List<string>();
            for (int i = 0; i < sources.Count; i++)
            {
                CfManifestSource s = sources[i];
                if (s == null) continue;
                string type = (s.type ?? "http").Trim().ToLowerInvariant();
                if (type == "http") { if (!string.IsNullOrEmpty(s.url)) lines.Add(s.url.Trim()); }
                else lines.Add(type + "|" + (s.shareUrl ?? "").Trim() + "|" + (s.pwd ?? "").Trim() + "|" + (s.file ?? "").Trim());
            }
            return string.Join("\n", lines.ToArray());
        }

        private static List<CfManifestSource> ParseSourceArray(IList raw, out string error)
        {
            error = "";
            List<CfManifestSource> list = new List<CfManifestSource>();
            if (raw == null) return list;
            for (int i = 0; i < raw.Count; i++)
            {
                Dictionary<string, object> d = raw[i] as Dictionary<string, object>;
                if (d == null) continue;
                CfManifestSource s = new CfManifestSource();
                s.type = DictStr(d, "type").ToLowerInvariant();
                if (s.type.Length == 0) s.type = "http";
                s.url = DictStr(d, "url");
                s.shareUrl = DictStr(d, "shareUrl");
                s.pwd = DictStr(d, "pwd");
                s.file = DictStr(d, "file");
                if (s.type == "http" && s.url.Length == 0) continue;
                if ((s.type == "lanzou" || s.type == "ilanzou" || s.type == "feijipan") && (s.shareUrl.Length == 0 || s.file.Length == 0)) continue;
                if (s.type != "http" && s.type != "lanzou" && s.type != "ilanzou" && s.type != "feijipan") continue;
                list.Add(s);
            }
            return list;
        }

        private static List<CfManifestAccount> ParseManifest(byte[] bytes, out string error)
        {
            error = "";
            try
            {
                string text = StripBomText(bytes).Trim();
                Dictionary<string, object> root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
                if (root == null) { error = "\u6e05\u5355\u6839\u8282\u70b9\u4e0d\u662f JSON \u5bf9\u8c61"; return null; }
                IList accountsRaw = root.ContainsKey("accounts") ? root["accounts"] as IList : null;
                if (accountsRaw == null) { error = "\u6e05\u5355\u7f3a\u5c11 accounts \u6570\u7ec4"; return null; }
                List<CfManifestAccount> accounts = new List<CfManifestAccount>();
                for (int i = 0; i < accountsRaw.Count; i++)
                {
                    Dictionary<string, object> d = accountsRaw[i] as Dictionary<string, object>;
                    if (d == null) continue;
                    CfManifestAccount a = new CfManifestAccount();
                    a.id = DictStr(d, "id");
                    a.name = DictStr(d, "name");
                    IList srcRaw = d.ContainsKey("sources") ? d["sources"] as IList : null;
                    string serr;
                    a.sources = ParseSourceArray(srcRaw, out serr);
                    if (a.sources.Count > 0) accounts.Add(a);
                }
                return accounts;
            }
            catch (Exception ex) { error = "\u6e05\u5355\u89e3\u6790\u5931\u8d25\uff1a" + ex.Message; return null; }
        }

        private static CfTokenChoice BestChoiceForSubLocked(string sub, CfCloudCache cloud, CfLocalStore local)
        {
            List<CfTokenChoice> candidates = new List<CfTokenChoice>();
            CfTokenChoice cloudBest = null;
            if (cloud != null && cloud.items != null)
            {
                for (int i = 0; i < cloud.items.Count; i++)
                {
                    CfCloudToken t = cloud.items[i];
                    if (t == null || !string.Equals(t.sub, sub, StringComparison.Ordinal)) continue;
                    string csub; long cexp;
                    if (!TryDecodeJwt(t.token, out csub, out cexp) || !string.Equals(csub, sub, StringComparison.Ordinal)) continue;
                    if (cloudBest == null || cexp > cloudBest.exp)
                    {
                        cloudBest = new CfTokenChoice();
                        cloudBest.sub = sub; cloudBest.name = t.name ?? ""; cloudBest.token = t.token; cloudBest.exp = cexp; cloudBest.source = "cloud"; cloudBest.hasCloud = true;
                    }
                }
            }
            if (cloudBest != null) candidates.Add(cloudBest);
            if (local != null && local.items != null)
            {
                for (int i = 0; i < local.items.Count; i++)
                {
                    CfLocalToken t = local.items[i];
                    if (t == null || !string.Equals(t.sub, sub, StringComparison.Ordinal)) continue;
                    string csub; long cexp;
                    if (!TryDecodeJwt(t.token, out csub, out cexp) || !string.Equals(csub, sub, StringComparison.Ordinal)) continue;
                    CfTokenChoice lc = new CfTokenChoice();
                    lc.sub = sub; lc.name = t.name ?? ""; lc.token = t.token; lc.exp = cexp; lc.source = "local"; lc.hasLocal = true;
                    candidates.Add(lc);
                }
            }
            long now = NowUnix();
            CfTokenChoice best = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                CfTokenChoice c = candidates[i];
                bool valid = c.exp > now + 30;
                if (best == null) { best = c; continue; }
                bool bestValid = best.exp > now + 30;
                if (valid != bestValid) { if (valid) best = c; continue; }
                if (c.exp > best.exp) { best = c; continue; }
                if (c.exp == best.exp && c.source == "local" && best.source != "local") best = c;
            }
            if (best != null)
            {
                best.hasLocal = false; best.hasCloud = false;
                if (local != null && local.items != null)
                    for (int i = 0; i < local.items.Count; i++) if (local.items[i] != null && local.items[i].sub == sub) best.hasLocal = true;
                if (cloud != null && cloud.items != null)
                    for (int i = 0; i < cloud.items.Count; i++) if (cloud.items[i] != null && cloud.items[i].sub == sub) best.hasCloud = true;
            }
            return best;
        }

        private static Dictionary<string, string> CollectSubsLocked(CfCloudCache cloud, CfLocalStore local)
        {
            Dictionary<string, string> map = new Dictionary<string, string>();
            if (cloud != null && cloud.items != null)
                for (int i = 0; i < cloud.items.Count; i++)
                {
                    CfCloudToken t = cloud.items[i];
                    if (t == null || string.IsNullOrEmpty(t.sub)) continue;
                    if (!map.ContainsKey(t.sub)) map[t.sub] = t.name ?? "";
                }
            if (local != null && local.items != null)
                for (int i = 0; i < local.items.Count; i++)
                {
                    CfLocalToken t = local.items[i];
                    if (t == null || string.IsNullOrEmpty(t.sub)) continue;
                    if (!map.ContainsKey(t.sub)) map[t.sub] = t.name ?? "";
                    else if (string.IsNullOrEmpty(map[t.sub])) map[t.sub] = t.name ?? "";
                }
            return map;
        }

        private static List<string> CollectOrderedSubsLocked(CfCloudCache cloud, CfLocalStore local)
        {
            List<string> list = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            if (local != null && local.items != null)
                for (int i = 0; i < local.items.Count; i++)
                {
                    CfLocalToken t = local.items[i];
                    if (t == null || string.IsNullOrEmpty(t.sub) || seen.Contains(t.sub)) continue;
                    seen.Add(t.sub); list.Add(t.sub);
                }
            if (cloud != null && cloud.items != null)
                for (int i = 0; i < cloud.items.Count; i++)
                {
                    CfCloudToken t = cloud.items[i];
                    if (t == null || string.IsNullOrEmpty(t.sub) || seen.Contains(t.sub)) continue;
                    seen.Add(t.sub); list.Add(t.sub);
                }
            return list;
        }

        private static string NormalizeAccountName(string raw)
        {
            string s = (raw ?? "").Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim();
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0) s = s.Replace("  ", " ");
            if (s.Length > 12) s = s.Substring(0, 12).Trim();
            return s;
        }

        private static bool EnsureAccountNamesLocked(CfPoolState state, List<string> subs)
        {
            if (state.accountNames == null) state.accountNames = new Dictionary<string, string>();
            bool changed = false;
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> missing = new List<string>();
            for (int i = 0; i < subs.Count; i++)
            {
                string key = KeyOfSub(subs[i]);
                string nm;
                if (state.accountNames.TryGetValue(key, out nm))
                {
                    string norm = NormalizeAccountName(nm);
                    if (norm.Length > 0)
                    {
                        if (!string.Equals(norm, nm, StringComparison.Ordinal)) { state.accountNames[key] = norm; changed = true; }
                        used.Add(norm);
                        continue;
                    }
                    state.accountNames.Remove(key);
                    changed = true;
                }
                missing.Add(key);
            }
            int num = 1;
            for (int i = 0; i < missing.Count; i++)
            {
                while (used.Contains("\u8d26\u53f7" + num)) num++;
                string nm = "\u8d26\u53f7" + num;
                state.accountNames[missing[i]] = nm;
                used.Add(nm);
                num++;
                changed = true;
            }
            return changed;
        }

        private static Dictionary<string, object> SnapshotLocked(CfPoolState state, CfCloudCache cloud, CfLocalStore local)
        {
            List<string> subs = CollectOrderedSubsLocked(cloud, local);
            if (EnsureAccountNamesLocked(state, subs)) SaveJson(StateFile, state);
            List<Dictionary<string, object>> accounts = new List<Dictionary<string, object>>();
            List<KeyValuePair<int, Dictionary<string, object>>> ordered = new List<KeyValuePair<int, Dictionary<string, object>>>();
            long now = NowUnix();
            foreach (string sub in subs)
            {
                CfTokenChoice best = BestChoiceForSubLocked(sub, cloud, local);
                if (best == null) continue;
                string key = KeyOfSub(sub);
                string name = "";
                state.accountNames.TryGetValue(key, out name);
                name = NormalizeAccountName(name);
                if (name.Length == 0) name = "\u8d26\u53f7" + MaskSub(sub);
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["key"] = key;
                d["name"] = name;
                d["subMasked"] = MaskSub(sub);
                d["source"] = best.source;
                d["expiresAt"] = ExpText(best.exp);
                d["expiresUnix"] = best.exp;
                d["expired"] = best.exp <= now + 30;
                d["remainingDays"] = (int)Math.Floor((best.exp - now) / 86400.0);
                d["selected"] = string.Equals(state.selectedSub, sub, StringComparison.Ordinal);
                d["hasLocal"] = best.hasLocal;
                d["hasCloud"] = best.hasCloud;
                ordered.Add(new KeyValuePair<int, Dictionary<string, object>>(best.exp > now + 30 ? 1 : 0, d));
            }
            ordered.Sort(delegate(KeyValuePair<int, Dictionary<string, object>> a, KeyValuePair<int, Dictionary<string, object>> b)
            {
                bool sa = Convert.ToBoolean(a.Value["selected"]);
                bool sb = Convert.ToBoolean(b.Value["selected"]);
                if (sa != sb) return sa ? -1 : 1;
                if (a.Key != b.Key) return a.Key > b.Key ? -1 : 1;
                long ea = Convert.ToInt64(a.Value["expiresUnix"]);
                long eb = Convert.ToInt64(b.Value["expiresUnix"]);
                if (ea != eb) return ea > eb ? -1 : 1;
                return string.CompareOrdinal(Convert.ToString(a.Value["name"]), Convert.ToString(b.Value["name"]));
            });
            for (int i = 0; i < ordered.Count; i++) accounts.Add(ordered[i].Value);

            bool selectedUsable = false;
            string selectedKey = "";
            for (int i = 0; i < accounts.Count; i++)
            {
                if (Convert.ToBoolean(accounts[i]["selected"]))
                {
                    selectedKey = Convert.ToString(accounts[i]["key"]);
                    selectedUsable = !Convert.ToBoolean(accounts[i]["expired"]);
                }
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["accounts"] = accounts;
            r["selectedKey"] = selectedKey;
            r["selectedUsable"] = selectedUsable;
            bool cloudBuiltin = state.manifestSources == null || state.manifestSources.Count == 0;
            r["cloudConfigured"] = true;
            r["cloudBuiltin"] = cloudBuiltin;
            r["cloudSourceCount"] = state.manifestSources == null ? 0 : state.manifestSources.Count;
            r["cloudSourceText"] = FormatSourceLines(state.manifestSources);
            r["cloudLastSync"] = state.cloudLastSync ?? "";
            r["cloudMessage"] = lastCloudMessage ?? "";
            r["cloudShareSource"] = ShareSourceForState(state);
            r["pendingImportCount"] = pendingImports.Count;
            return r;
        }

        internal static Dictionary<string, object> Snapshot()
        {
            lock (Sync)
            {
                return SnapshotLocked(LoadState(), LoadCloudCache(), LoadImports());
            }
        }

        internal static Dictionary<string, object> SaveCloudSources(string text)
        {
            string err;
            List<CfManifestSource> sources = ParseSourceLines(text, out err);
            if (sources == null) throw new BridgeException(err);
            lock (Sync)
            {
                CfPoolState st = LoadState();
                st.manifestSources = sources;
                st.cloudLastUsedRoute = 0;
                SaveJson(StateFile, st);
                lastCloudMessage = sources.Count == 0 ? "\u5df2\u5207\u6362\u4e3a\u5185\u7f6e\u516c\u5f00\u4e91\u7aef\u6e05\u5355" : "\u4e91\u7aef\u6e05\u5355\u5730\u5740\u5df2\u4fdd\u5b58\uff0c\u70b9\u51fb\u300c\u5237\u65b0\u4e91\u7aef\u300d\u751f\u6548";
                return SnapshotLocked(st, LoadCloudCache(), LoadImports());
            }
        }

        internal static Dictionary<string, object> SelectAccount(string key)
        {
            key = (key ?? "").Trim().ToLowerInvariant();
            lock (Sync)
            {
                CfPoolState st = LoadState();
                CfCloudCache cloud = LoadCloudCache();
                CfLocalStore local = LoadImports();
                if (key.Length == 0)
                    throw new BridgeException("\u8bf7\u5148\u9009\u62e9\u8d26\u53f7");
                List<string> orderedSubs = CollectOrderedSubsLocked(cloud, local);
                string found = null;
                foreach (string sub in orderedSubs) { if (string.Equals(KeyOfSub(sub), key, StringComparison.OrdinalIgnoreCase)) { found = sub; break; } }
                if (found == null) throw new BridgeException("\u627e\u4e0d\u5230\u6240\u9009\u8d26\u53f7\uff0c\u8bf7\u5237\u65b0\u540e\u91cd\u8bd5");
                st.selectedSub = found;
                SaveJson(StateFile, st);
                return SnapshotLocked(st, cloud, local);
            }
        }

        internal static Dictionary<string, object> RenameAccount(string key, string newName)
        {
            key = (key ?? "").Trim().ToLowerInvariant();
            string name = NormalizeAccountName(newName);
            if (name.Length == 0) throw new BridgeException("\u8d26\u53f7\u540d\u79f0\u4e0d\u80fd\u4e3a\u7a7a");
            lock (Sync)
            {
                CfPoolState st = LoadState();
                CfCloudCache cloud = LoadCloudCache();
                CfLocalStore local = LoadImports();
                List<string> subs = CollectOrderedSubsLocked(cloud, local);
                if (EnsureAccountNamesLocked(st, subs)) SaveJson(StateFile, st);
                string targetSub = null;
                for (int i = 0; i < subs.Count; i++)
                {
                    if (string.Equals(KeyOfSub(subs[i]), key, StringComparison.OrdinalIgnoreCase)) { targetSub = subs[i]; break; }
                }
                if (targetSub == null) throw new BridgeException("\u627e\u4e0d\u5230\u8981\u91cd\u547d\u540d\u7684\u8d26\u53f7\uff0c\u8bf7\u5237\u65b0\u540e\u91cd\u8bd5");
                for (int i = 0; i < subs.Count; i++)
                {
                    if (string.Equals(subs[i], targetSub, StringComparison.Ordinal)) continue;
                    string otherKey = KeyOfSub(subs[i]);
                    string otherName = "";
                    if (st.accountNames != null) st.accountNames.TryGetValue(otherKey, out otherName);
                    otherName = NormalizeAccountName(otherName);
                    if (otherName.Length > 0 && string.Equals(otherName, name, StringComparison.OrdinalIgnoreCase))
                        throw new BridgeException("\u5df2\u5b58\u5728\u540c\u540d\u8d26\u53f7\u300c" + name + "\u300d");
                }
                st.accountNames[key] = name;
                SaveJson(StateFile, st);
                AppLog.Info("Renamed " + MaskSub(targetSub) + " -> " + name);
                return SnapshotLocked(st, cloud, local);
            }
        }

        internal static Dictionary<string, object> ShareAccount(string key)
        {
            key = (key ?? "").Trim().ToLowerInvariant();
            string sub = null;
            string name = "";
            string token = "";
            lock (Sync)
            {
                if (key.Length == 0) throw new BridgeException("\u8bf7\u5148\u9009\u62e9\u8d26\u53f7");
                CfPoolState st = LoadState();
                CfCloudCache cloud = LoadCloudCache();
                CfLocalStore local = LoadImports();
                List<string> subs = CollectOrderedSubsLocked(cloud, local);
                for (int i = 0; i < subs.Count; i++)
                {
                    if (string.Equals(KeyOfSub(subs[i]), key, StringComparison.OrdinalIgnoreCase)) { sub = subs[i]; break; }
                }
                if (sub == null) throw new BridgeException("\u627e\u4e0d\u5230\u8981\u5206\u4eab\u7684\u8d26\u53f7\uff0c\u8bf7\u5237\u65b0\u540e\u91cd\u8bd5");
                CfTokenChoice best = BestChoiceForSubLocked(sub, cloud, local);
                if (best == null || string.IsNullOrEmpty(best.token)) throw new BridgeException("\u627e\u4e0d\u5230\u8be5\u8d26\u53f7\u7684\u53ef\u7528\u51ed\u636e");
                if (best.exp <= NowUnix() + 30) throw new BridgeException("\u8be5\u8d26\u53f7\u5df2\u8fc7\u671f\uff0c\u65e0\u6cd5\u5206\u4eab");
                token = best.token.Trim();
                if (st.accountNames != null) st.accountNames.TryGetValue(key, out name);
                name = NormalizeAccountName(name);
                if (name.Length == 0) name = "\u8d26\u53f7" + MaskSub(sub);
            }

            string ciphertext;
            try { ciphertext = AccountShareClient.EncryptAccount(token, name); }
            catch { throw new BridgeException("\u5206\u4eab\u5185\u5bb9\u52a0\u5bc6\u5931\u8d25\uff0c\u8bf7\u7a0d\u540e\u91cd\u8bd5"); }
            AppLog.Info("Prepared encrypted share for " + MaskSub(sub));
            Dictionary<string, object> result = new Dictionary<string, object>();
            result["prepared"] = true;
            result["ciphertext"] = ciphertext;
            result["name"] = name;
            result["subMasked"] = MaskSub(sub);
            return result;
        }

        internal static Dictionary<string, object> OwnedMods(string key)
        {
            key = (key ?? "").Trim().ToLowerInvariant();
            string targetSub = null;
            string targetName = "";
            string targetToken = "";
            List<string> allTokens = new List<string>();
            lock (Sync)
            {
                if (key.Length == 0) throw new BridgeException("\u8bf7\u5148\u9009\u62e9\u8d26\u53f7");
                CfPoolState st = LoadState();
                CfCloudCache cloud = LoadCloudCache();
                CfLocalStore local = LoadImports();
                List<string> subs = CollectOrderedSubsLocked(cloud, local);
                for (int i = 0; i < subs.Count; i++)
                {
                    if (string.Equals(KeyOfSub(subs[i]), key, StringComparison.OrdinalIgnoreCase)) { targetSub = subs[i]; break; }
                }
                if (targetSub == null) throw new BridgeException("\u627e\u4e0d\u5230\u6240\u9009\u8d26\u53f7\uff0c\u8bf7\u5237\u65b0\u540e\u91cd\u8bd5");
                for (int i = 0; i < subs.Count; i++)
                {
                    CfTokenChoice c = BestChoiceForSubLocked(subs[i], cloud, local);
                    if (c == null || string.IsNullOrEmpty(c.token) || c.exp <= NowUnix() + 30) continue;
                    string tk = c.token.Trim();
                    if (string.Equals(subs[i], targetSub, StringComparison.Ordinal))
                    {
                        targetToken = tk;
                        if (st.accountNames != null) st.accountNames.TryGetValue(key, out targetName);
                        targetName = NormalizeAccountName(targetName);
                        if (targetName.Length == 0) targetName = "\u8d26\u53f7" + MaskSub(targetSub);
                    }
                    else allTokens.Add(tk);
                }
            }
            if (targetToken.Length == 0) throw new BridgeException("\u627e\u4e0d\u5230\u8be5\u8d26\u53f7\u7684\u53ef\u7528\u51ed\u636e");
            List<CfOwnedMod> mine;
            try { mine = CfModsClient.GetOwnedMods(targetToken, false); }
            catch (Exception ex) { throw new BridgeException("\u67e5\u8be2\u5df2\u8d2d MOD \u5931\u8d25\uff1a" + SafeErr(ex)); }

            Dictionary<int, int> counts = new Dictionary<int, int>();
            for (int i = 0; i < allTokens.Count; i++)
            {
                try
                {
                    List<CfOwnedMod> other = CfModsClient.GetOwnedMods(allTokens[i], false);
                    HashSet<int> ids = new HashSet<int>();
                    for (int j = 0; j < other.Count; j++) ids.Add(other[j].id);
                    foreach (int id in ids)
                    {
                        int n; counts.TryGetValue(id, out n); counts[id] = n + 1;
                    }
                }
                catch { }
            }
            List<object> mods = new List<object>();
            for (int i = 0; i < mine.Count; i++)
            {
                CfOwnedMod m = mine[i];
                int dup; counts.TryGetValue(m.id, out dup);
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["id"] = m.id; o["name"] = m.name; o["logo"] = m.logo; o["duplicateCount"] = dup;
                mods.Add(o);
            }
            Dictionary<string, object> result = new Dictionary<string, object>();
            result["accountName"] = targetName;
            result["total"] = mine.Count;
            result["mods"] = mods;
            AppLog.Info("Loaded owned mods for " + MaskSub(targetSub) + ": " + mine.Count);
            return result;
        }

        internal static Dictionary<string, object> AllOwnedMods()
        {
            List<Dictionary<string, object>> metas = new List<Dictionary<string, object>>();
            List<string> tokens = new List<string>();
            List<bool> expiredFlags = new List<bool>();
            lock (Sync)
            {
                CfPoolState st = LoadState();
                CfCloudCache cloud = LoadCloudCache();
                CfLocalStore local = LoadImports();
                List<string> subs = CollectOrderedSubsLocked(cloud, local);
                long now = NowUnix();
                for (int i = 0; i < subs.Count; i++)
                {
                    CfTokenChoice c = BestChoiceForSubLocked(subs[i], cloud, local);
                    if (c == null) continue;
                    string key = KeyOfSub(subs[i]);
                    string name = "";
                    if (st.accountNames != null) st.accountNames.TryGetValue(key, out name);
                    name = NormalizeAccountName(name);
                    if (name.Length == 0) name = "\u8d26\u53f7" + MaskSub(subs[i]);
                    Dictionary<string, object> meta = new Dictionary<string, object>();
                    meta["key"] = key;
                    meta["name"] = name;
                    meta["subMasked"] = MaskSub(subs[i]);
                    meta["source"] = c.source;
                    meta["expiresAt"] = ExpText(c.exp);
                    meta["expiresUnix"] = c.exp;
                    bool isExpired = c.exp <= now + 30;
                    meta["expired"] = isExpired;
                    metas.Add(meta);
                    tokens.Add((c.token ?? "").Trim());
                    expiredFlags.Add(isExpired);
                }
            }
            List<List<CfOwnedMod>> fetched = new List<List<CfOwnedMod>>();
            List<string> errors = new List<string>();
            Dictionary<int, int> counts = new Dictionary<int, int>();
            for (int i = 0; i < metas.Count; i++)
            {
                List<CfOwnedMod> mine = null;
                string err = "";
                if (expiredFlags[i] || tokens[i].Length == 0) err = "\u8d26\u53f7\u5df2\u8fc7\u671f\u6216\u51ed\u636e\u7f3a\u5931";
                else
                {
                    try { mine = CfModsClient.GetOwnedMods(tokens[i], false); }
                    catch (Exception ex) { err = "\u67e5\u8be2\u5931\u8d25\uff1a" + SafeErr(ex); }
                }
                if (mine == null) mine = new List<CfOwnedMod>();
                fetched.Add(mine);
                errors.Add(err);
                HashSet<int> ids = new HashSet<int>();
                for (int j = 0; j < mine.Count; j++) ids.Add(mine[j].id);
                foreach (int id in ids)
                {
                    int n; counts.TryGetValue(id, out n); counts[id] = n + 1;
                }
            }
            List<object> accounts = new List<object>();
            for (int i = 0; i < metas.Count; i++)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> kv in metas[i]) o[kv.Key] = kv.Value;
                List<CfOwnedMod> mine = fetched[i];
                List<object> mods = new List<object>();
                for (int j = 0; j < mine.Count; j++)
                {
                    CfOwnedMod m = mine[j];
                    int total; counts.TryGetValue(m.id, out total);
                    Dictionary<string, object> mo = new Dictionary<string, object>();
                    mo["id"] = m.id;
                    mo["name"] = m.name;
                    mo["logo"] = m.logo;
                    mo["duplicateCount"] = total > 0 ? total - 1 : 0;
                    mods.Add(mo);
                }
                o["error"] = errors[i];
                o["total"] = mine.Count;
                o["mods"] = mods;
                accounts.Add(o);
            }
            Dictionary<string, object> result = new Dictionary<string, object>();
            result["accounts"] = accounts;
            return result;
        }

        private static string SafeErr(Exception ex)
        {
            string m = ex == null ? "" : (ex.Message ?? "");
            if (m.Length > 120) m = m.Substring(0, 120);
            return m;
        }

        internal static Dictionary<string, object> RemoveLocalAccount(string key)
        {
            key = (key ?? "").Trim().ToLowerInvariant();
            lock (Sync)
            {
                CfPoolState st = LoadState();
                CfCloudCache cloud = LoadCloudCache();
                CfLocalStore local = LoadImports();
                string found = null;
                foreach (CfLocalToken t in local.items)
                {
                    if (t != null && string.Equals(KeyOfSub(t.sub), key, StringComparison.OrdinalIgnoreCase)) { found = t.sub; break; }
                }
                if (found == null) throw new BridgeException("\u627e\u4e0d\u5230\u8981\u5220\u9664\u7684\u672c\u5730\u5bfc\u5165\u8d26\u53f7");
                local.items.RemoveAll(delegate(CfLocalToken t) { return t != null && string.Equals(t.sub, found, StringComparison.Ordinal); });
                SaveProtected(ImportsFile, local);
                bool stillExists = false;
                if (cloud.items != null)
                    for (int i = 0; i < cloud.items.Count; i++) if (cloud.items[i] != null && cloud.items[i].sub == found) { stillExists = true; break; }
                if (!stillExists && st.selectedSub == found) st.selectedSub = "";
                SaveJson(StateFile, st);
                AppLog.Info("Removed local account " + MaskSub(found));
                return SnapshotLocked(st, cloud, local);
            }
        }

        private static Dictionary<string, long> CurrentExpBySubLocked(CfCloudCache cloud, CfLocalStore local)
        {
            Dictionary<string, long> map = new Dictionary<string, long>();
            List<string> subs = CollectOrderedSubsLocked(cloud, local);
            for (int i = 0; i < subs.Count; i++)
            {
                CfTokenChoice b = BestChoiceForSubLocked(subs[i], cloud, local);
                if (b != null) map[subs[i]] = b.exp;
            }
            return map;
        }

        private static void BuildExistingNameMapLocked(CfPoolState state, List<string> subs, Dictionary<string, string> outMap)
        {
            outMap.Clear();
            for (int i = 0; i < subs.Count; i++)
            {
                string key = KeyOfSub(subs[i]);
                string nm = "";
                if (state.accountNames != null) state.accountNames.TryGetValue(key, out nm);
                nm = NormalizeAccountName(nm);
                if (nm.Length == 0) nm = "\u8d26\u53f7" + MaskSub(subs[i]);
                outMap[subs[i]] = nm;
            }
        }

        private static bool PreviewNameUsed(string candidate, Dictionary<string, string> existingNames, List<string> reservedNames)
        {
            foreach (string v in existingNames.Values) if (string.Equals(v, candidate, StringComparison.OrdinalIgnoreCase)) return true;
            for (int i = 0; i < reservedNames.Count; i++) if (string.Equals(reservedNames[i], candidate, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string NextPreviewName(string sub, Dictionary<string, string> existingNames, List<string> reservedNames)
        {
            string existing;
            if (existingNames.TryGetValue(sub, out existing) && existing.Length > 0) return existing;
            int n = 1;
            while (PreviewNameUsed("\u8d26\u53f7" + n, existingNames, reservedNames)) n++;
            string nm = "\u8d26\u53f7" + n;
            reservedNames.Add(nm);
            return nm;
        }

        private static void AddPreviewItem(List<Dictionary<string, object>> items, List<CfPendingImport> pending, Dictionary<string, long> currentExp, Dictionary<string, string> existingNames, List<string> reservedNames, string token, string name, string fileName)
        {
            Dictionary<string, object> row = new Dictionary<string, object>();
            row["fileName"] = fileName ?? "";
            string sub; long exp;
            string t = (token ?? "").Trim();
            if (!TryDecodeJwt(t, out sub, out exp))
            {
                row["valid"] = false; row["error"] = "\u4e0d\u662f\u6709\u6548\u7684\u8d26\u53f7\u767b\u5f55\u51ed\u636e";
                items.Add(row);
                return;
            }
            long now = NowUnix();
            if (exp <= now + 30)
            {
                row["valid"] = false; row["error"] = "\u51ed\u636e\u5df2\u8fc7\u671f\uff08" + ExpText(exp) + "\uff09"; row["subMasked"] = MaskSub(sub);
                items.Add(row);
                return;
            }
            string nm = NextPreviewName(sub, existingNames, reservedNames);
            row["valid"] = true;
            row["name"] = nm;
            row["subMasked"] = MaskSub(sub);
            row["expiresAt"] = ExpText(exp);
            row["remainingDays"] = (int)Math.Floor((exp - now) / 86400.0);
            bool exists = currentExp.ContainsKey(sub);
            row["action"] = exists ? "\u66f4\u65b0\u8d26\u53f7" : "\u65b0\u589e\u8d26\u53f7";
            long oldExp = 0;
            if (exists) { currentExp.TryGetValue(sub, out oldExp); }
            row["newer"] = exists ? (exp > oldExp) : true;
            row["oldExpiresAt"] = exists ? ExpText(oldExp) : "";
            items.Add(row);
            CfPendingImport p = new CfPendingImport();
            p.sub = sub; p.name = nm; p.token = t; p.exp = exp; p.fileName = fileName ?? "";
            pending.Add(p);
        }

        internal static Dictionary<string, object> PreviewImportFiles(string[] paths)
        {
            List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
            List<CfPendingImport> pending = new List<CfPendingImport>();
            lock (Sync)
            {
                CfCloudCache cloud = LoadCloudCache();
                CfLocalStore local = LoadImports();
                CfPoolState state = LoadState();
                List<string> orderedSubs = CollectOrderedSubsLocked(cloud, local);
                if (EnsureAccountNamesLocked(state, orderedSubs)) SaveJson(StateFile, state);
                Dictionary<string, string> existingNames = new Dictionary<string, string>(StringComparer.Ordinal);
                BuildExistingNameMapLocked(state, orderedSubs, existingNames);
                List<string> reservedNames = new List<string>();
                Dictionary<string, long> currentExp = CurrentExpBySubLocked(cloud, local);
                if (paths != null)
                {
                    for (int fi = 0; fi < paths.Length; fi++)
                    {
                        string path = paths[fi] ?? "";
                        string fn = "";
                        try { fn = Path.GetFileName(path); } catch { fn = path; }
                        try
                        {
                            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                            {
                                Dictionary<string, object> bad = new Dictionary<string, object>();
                                bad["valid"] = false; bad["fileName"] = fn; bad["error"] = "\u6587\u4ef6\u4e0d\u5b58\u5728"; items.Add(bad); continue;
                            }
                            FileInfo fiInfo = new FileInfo(path);
                            if (fiInfo.Length > MaxSmallFileBytes)
                            {
                                Dictionary<string, object> bad = new Dictionary<string, object>();
                                bad["valid"] = false; bad["fileName"] = fn; bad["error"] = "\u6587\u4ef6\u8d85\u8fc7 256 KB \u9650\u5236"; items.Add(bad); continue;
                            }
                            byte[] bytes = File.ReadAllBytes(path);
                            string text = StripBomText(bytes).Trim();
                            Dictionary<string, object> root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
                            if (root == null) throw new Exception("\u6839\u8282\u70b9\u5fc5\u987b\u662f JSON \u5bf9\u8c61");
                            bool hasRootTokenKey = root.ContainsKey("authToken");
                            string rootToken = DictStr(root, "authToken");
                            if (rootToken.Length > 0)
                            {
                                string rootName = DictStr(root, "name");
                                if (rootName.Length == 0) rootName = DictStr(root, "displayName");
                                AddPreviewItem(items, pending, currentExp, existingNames, reservedNames, rootToken, rootName, fn);
                                continue;
                            }
                            if (hasRootTokenKey)
                            {
                                Dictionary<string, object> bad = new Dictionary<string, object>();
                                bad["valid"] = false; bad["fileName"] = fn; bad["error"] = "authToken \u4e3a\u7a7a\uff08\u8d26\u53f7\u53ef\u80fd\u5c1a\u672a\u767b\u5f55\u6216\u5df2\u9000\u51fa\uff09"; items.Add(bad); continue;
                            }
                            IList arr = root.ContainsKey("accounts") ? root["accounts"] as IList : null;
                            if (arr == null)
                            {
                                Dictionary<string, object> bad = new Dictionary<string, object>();
                                bad["valid"] = false; bad["fileName"] = fn; bad["error"] = "\u6ca1\u6709\u627e\u5230\u767b\u5f55\u51ed\u636e\uff08\u8fd9\u4e0d\u662f\u6709\u6548\u7684\u8d26\u53f7\u6587\u4ef6\uff09"; items.Add(bad); continue;
                            }
                            for (int i = 0; i < arr.Count; i++)
                            {
                                Dictionary<string, object> d = arr[i] as Dictionary<string, object>;
                                if (d == null)
                                {
                                    Dictionary<string, object> bad = new Dictionary<string, object>();
                                    bad["valid"] = false; bad["fileName"] = fn; bad["error"] = "\u7b2c " + (i + 1) + " \u4e2a\u8d26\u53f7\u683c\u5f0f\u65e0\u6548"; items.Add(bad); continue;
                                }
                                string tok = DictStr(d, "authToken");
                                if (tok.Length == 0)
                                {
                                    Dictionary<string, object> bad = new Dictionary<string, object>();
                                    bad["valid"] = false; bad["fileName"] = fn; bad["error"] = "\u7b2c " + (i + 1) + " \u4e2a\u8d26\u53f7\u7f3a\u5c11 authToken\uff08\u4e91\u7aef\u6e05\u5355\u4e0d\u80fd\u4f5c\u4e3a\u672c\u5730\u8d26\u53f7\u5305\u5bfc\u5165\uff09"; items.Add(bad); continue;
                                }
                                string nm = DictStr(d, "name");
                                if (nm.Length == 0) nm = DictStr(d, "displayName");
                                if (nm.Length == 0) nm = DictStr(d, "id");
                                AddPreviewItem(items, pending, currentExp, existingNames, reservedNames, tok, nm, fn);
                            }
                        }
                        catch (Exception ex)
                        {
                            Dictionary<string, object> bad = new Dictionary<string, object>();
                            bad["valid"] = false; bad["fileName"] = fn; bad["error"] = ex.Message;
                            items.Add(bad);
                        }
                    }
                }
            }
            lock (Sync)
            {
                pendingImports.Clear();
                pendingImports.AddRange(pending);
            }
            int valid = 0, invalid = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (Convert.ToBoolean(items[i].ContainsKey("valid") ? items[i]["valid"] : false)) valid++; else invalid++;
            }
            Dictionary<string, object> r = new Dictionary<string, object>();
            r["items"] = items;
            r["validCount"] = valid;
            r["invalidCount"] = invalid;
            r["pendingCount"] = pending.Count;
            return r;
        }

        internal static Dictionary<string, object> ApplyPendingImport()
        {
            lock (Sync)
            {
                if (pendingImports.Count == 0) throw new BridgeException("\u6ca1\u6709\u5f85\u5bfc\u5165\u7684\u8d26\u53f7\uff0c\u8bf7\u91cd\u65b0\u9009\u62e9 JSON \u6587\u4ef6");
                CfPoolState st = LoadState();
                CfLocalStore local = LoadImports();
                List<CfPendingImport> applied = new List<CfPendingImport>();
                for (int i = 0; i < pendingImports.Count; i++)
                {
                    CfPendingImport p = pendingImports[i];
                    if (p == null || string.IsNullOrEmpty(p.sub) || string.IsNullOrEmpty(p.token)) continue;
                    string sub; long exp;
                    if (!TryDecodeJwt(p.token, out sub, out exp) || exp <= NowUnix() + 30) continue;
                    CfLocalToken existing = null;
                    for (int k = 0; k < local.items.Count; k++)
                    {
                        if (local.items[k] != null && local.items[k].sub == sub) { existing = local.items[k]; break; }
                    }
                    if (existing == null)
                    {
                        existing = new CfLocalToken();
                        existing.sub = sub;
                        existing.name = p.name;
                        local.items.Add(existing);
                    }
                    else if (!string.IsNullOrEmpty(p.name)) existing.name = p.name;
                    existing.token = p.token;
                    existing.exp = exp;
                    existing.importedAt = NowText();
                    applied.Add(p);
                }
                if (applied.Count == 0) throw new BridgeException("\u6ca1\u6709\u53ef\u5bfc\u5165\u7684\u6709\u6548\u8d26\u53f7\uff08\u51ed\u636e\u53ef\u80fd\u5df2\u8fc7\u671f\uff09");
                SaveProtected(ImportsFile, local);
                CfCloudCache cloud = LoadCloudCache();
                CfTokenChoice first = BestChoiceForSubLocked(applied[0].sub, cloud, local);
                if (first != null && first.exp > NowUnix() + 30)
                {
                    st.selectedSub = applied[0].sub;
                }
                SaveJson(StateFile, st);
                pendingImports.Clear();
                lastCloudMessage = "\u5df2\u5bfc\u5165 " + applied.Count + " \u4e2a\u672c\u5730\u8d26\u53f7";
                AppLog.Ok("Imported local accounts: " + applied.Count);
                return SnapshotLocked(st, cloud, local);
            }
        }

        private static string FetchManifestFirst(List<CfManifestSource> sources, out List<CfManifestAccount> accounts, out string error)
        {
            accounts = null;
            error = "";
            string used = "";
            for (int i = 0; i < sources.Count; i++)
            {
                try
                {
                    byte[] raw = FetchSourceBytes(sources[i], MaxSmallFileBytes);
                    string perr;
                    List<CfManifestAccount> list = ParseManifest(raw, out perr);
                    if (list == null) { error = perr; continue; }
                    accounts = list;
                    used = "route " + (i + 1);
                    return used;
                }
                catch (Exception ex) { error = ex.Message; }
            }
            if (string.IsNullOrEmpty(error)) error = "\u6ca1\u6709\u53ef\u7528\u7684\u4e91\u7aef\u6e05\u5355\u6765\u6e90";
            return "";
        }

        internal static Dictionary<string, object> RefreshCloud()
        {
            lock (Sync)
            {
                CfPoolState st = LoadState();
                List<CfManifestSource> sources = EffectiveManifestSources(st);
                List<CfManifestAccount> accounts;
                string error;
                string used = FetchManifestFirst(sources, out accounts, out error);
                CfCloudCache cache = LoadCloudCache();
                CfLocalStore local = LoadImports();
                if (accounts == null)
                {
                    lastCloudMessage = "\u4e91\u7aef\u5237\u65b0\u5931\u8d25\uff0c\u5df2\u4f7f\u7528\u7f13\u5b58\uff1a" + error;
                    AppLog.Warn("Cloud refresh failed; using cache");
                    st.cloudLastUsedRoute = 0;
                    SaveJson(StateFile, st);
                    return SnapshotLocked(st, cache, local);
                }
                Dictionary<string, CfCloudToken> bySub = new Dictionary<string, CfCloudToken>();
                int fetched = 0, failed = 0;
                for (int i = 0; i < accounts.Count; i++)
                {
                    CfManifestAccount acc = accounts[i];
                    string expectedSub = null;
                    CfCloudToken best = null;
                    for (int k = 0; k < acc.sources.Count; k++)
                    {
                        try
                        {
                            byte[] raw = FetchSourceBytes(acc.sources[k], TokenMaxBytes);
                            string tok;
                            if (!TryParseTokenFile(raw, out tok)) { failed++; continue; }
                            string sub; long exp;
                            if (!TryDecodeJwt(tok, out sub, out exp)) { failed++; continue; }
                            if (exp <= NowUnix() + 30) { failed++; continue; }
                            if (expectedSub == null) expectedSub = sub;
                            else if (!string.Equals(expectedSub, sub, StringComparison.Ordinal))
                            {
                                AppLog.Warn("Account " + (acc.name ?? acc.id) + ": source token belongs to another account; ignored");
                                failed++;
                                continue;
                            }
                            if (best == null || exp > best.exp)
                            {
                                CfCloudToken c = new CfCloudToken();
                                c.name = (acc.name ?? "").Trim();
                                c.sub = sub; c.token = tok; c.exp = exp; c.fetchedAt = NowText();
                                best = c;
                            }
                        }
                        catch { failed++; }
                    }
                    if (best != null)
                    {
                        bySub[best.sub] = best;
                        fetched++;
                    }
                    else failed++;
                }
                cache.items = new List<CfCloudToken>(bySub.Values);
                SaveProtected(CloudCacheFile, cache);
                st.cloudLastSync = NowText();
                st.cloudLastUsedRoute = 0;
                if (used.StartsWith("route ", StringComparison.OrdinalIgnoreCase))
                {
                    int route;
                    if (int.TryParse(used.Substring(6).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out route)) st.cloudLastUsedRoute = route;
                }
                SaveJson(StateFile, st);
                lastCloudMessage = "\u4e91\u7aef\u5df2\u5237\u65b0\uff1a" + fetched + " \u4e2a\u8d26\u53f7" + (failed > 0 ? "\uff0c" + failed + " \u4e2a\u6765\u6e90\u5931\u8d25" : "");
                AppLog.Ok("Cloud refreshed: " + fetched + " account(s)" + (failed > 0 ? ", " + failed + " source(s) failed" : "") + " via " + used);
                return SnapshotLocked(st, cache, local);
            }
        }

        internal static bool HasSelectedUsableAccount()
        {
            try
            {
                lock (Sync)
                {
                    CfPoolState st = LoadState();
                    if (string.IsNullOrEmpty(st.selectedSub)) return false;
                    CfTokenChoice c = BestChoiceForSubLocked(st.selectedSub, LoadCloudCache(), LoadImports());
                    return c != null && c.exp > NowUnix() + 30;
                }
            }
            catch { return false; }
        }

        private static string LiveUserInfoPath(string win64)
        {
            return Path.Combine(win64, "ShooterGame", "ModsUserData", "83374", "local", "user_info.json");
        }

        internal static string LiveUserInfoPathForExe(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return "";
            string win64 = "";
            try { win64 = Path.GetDirectoryName(exePath) ?? ""; } catch { win64 = ""; }
            if (win64.Length == 0) return "";
            return LiveUserInfoPath(win64);
        }

        internal static bool DeleteLiveUserInfo(string exePath)
        {
            string livePath = LiveUserInfoPathForExe(exePath);
            if (livePath.Length == 0) throw new BridgeException("\u672a\u627e\u5230\u6e38\u620f\u76ee\u5f55\uff0c\u65e0\u6cd5\u5b9a\u4f4d\u672c\u5730\u767b\u5f55\u4f1a\u8bdd\u6587\u4ef6");
            if (IsGameRunning()) throw new BridgeException("\u6e38\u620f\u6b63\u5728\u8fd0\u884c\u4e2d\uff0c\u8bf7\u5148\u9000\u51fa\u6e38\u620f");
            bool existed = File.Exists(livePath);
            if (existed)
            {
                try { File.Delete(livePath); }
                catch (Exception ex) { throw new BridgeException("\u5220\u9664\u672c\u5730\u767b\u5f55\u4f1a\u8bdd\u6587\u4ef6\u5931\u8d25\uff1a" + ex.Message); }
            }
            return existed;
        }

        private static void ApplyTokenToLive(string livePath, string token)
        {
            string dir = Path.GetDirectoryName(livePath);
            if (!Directory.Exists(dir)) throw new Exception("\u627e\u4e0d\u5230\u6e38\u620f CurseForge \u4f1a\u8bdd\u76ee\u5f55\uff1a" + dir);
            Dictionary<string, object> obj = new Dictionary<string, object>();
            obj["authToken"] = token;
            obj["installedMods"] = new object[0];
            obj["subscribedToInstalledMods"] = false;
            try
            {
                if (File.Exists(livePath))
                {
                    Dictionary<string, object> old = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(StripBomText(File.ReadAllBytes(livePath)));
                    if (old != null)
                    {
                        if (old.ContainsKey("installedMods")) obj["installedMods"] = old["installedMods"];
                        if (old.ContainsKey("subscribedToInstalledMods")) obj["subscribedToInstalledMods"] = old["subscribedToInstalledMods"];
                    }
                }
            }
            catch { }
            string text = new JavaScriptSerializer().Serialize(obj);
            SaveAtomic(livePath, new UTF8Encoding(false).GetBytes(text));
        }

        private static void RestoreLive(string livePath, byte[] oldBytes)
        {
            try
            {
                if (oldBytes == null) { if (File.Exists(livePath)) File.Delete(livePath); }
                else SaveAtomic(livePath, oldBytes);
            }
            catch { }
        }

        private static string EnsureEmbeddedDll(string win64)
        {
            byte[] data = Program.ReadResourceBytes(DllFileName);
            if (data == null || data.Length < 1024) throw new Exception("\u7a0b\u5e8f\u5185\u5d4c\u7684\u8d26\u53f7\u7ec4\u4ef6\u4e0d\u5b8c\u6574");
            string path = Path.Combine(win64, DllFileName);
            bool same = false;
            try
            {
                if (File.Exists(path))
                {
                    FileInfo fi = new FileInfo(path);
                    if (fi.Length == data.Length)
                    {
                        byte[] old = File.ReadAllBytes(path);
                        same = old.Length == data.Length;
                        for (int i = 0; same && i < data.Length; i++) if (old[i] != data[i]) same = false;
                    }
                }
            }
            catch { same = false; }
            if (!same) SaveAtomic(path, data);
            return path;
        }

        private static void WriteDllConfig(string win64, string arg)
        {
            Dictionary<string, object> cfg = new Dictionary<string, object>();
            cfg["schema"] = 1;
            cfg["enabled"] = false;
            cfg["mode"] = "copy_on_start";
            cfg["accountsFile"] = "";
            cfg["syncOnExit"] = false;
            cfg["cfApiHost"] = "";
            cfg["logFile"] = "cf-account-switch.log";
#if ASHBY_DLL_PROXY
            cfg["userInfoFile"] = arg ?? "";
            cfg["cfApiMode"] = "embedded";
            cfg["cfApiBaseUrl"] = "";
            cfg["cfApiToken"] = "";
#else
            cfg["userInfoFile"] = "";
            cfg["cfApiMode"] = "local";
            cfg["cfApiBaseUrl"] = arg ?? "";
#endif
            string text = new JavaScriptSerializer().Serialize(cfg);
            SaveAtomic(Path.Combine(win64, DllConfigName), new UTF8Encoding(false).GetBytes(text));
        }

        private static bool IsGameRunning()
        {
            Process[] ps = Process.GetProcessesByName("ArkAscended");
            bool running = ps.Length > 0;
            for (int i = 0; i < ps.Length; i++) { try { ps[i].Dispose(); } catch { } }
            return running;
        }

        private static void BackupLiveToken(string livePath)
        {
            try
            {
                if (!File.Exists(livePath)) return;
                string dir = Path.Combine(StoreDir, "backups");
                Directory.CreateDirectory(dir);
                byte[] raw = File.ReadAllBytes(livePath);
                string file = Path.Combine(dir, "live_user_info_" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".bak");
                SaveAtomic(file, Protect(raw));
                string[] files = Directory.GetFiles(dir, "live_user_info_*.bak");
                if (files.Length > 20)
                {
                    Array.Sort(files, StringComparer.Ordinal);
                    for (int i = 0; i < files.Length - 20; i++) { try { File.Delete(files[i]); } catch { } }
                }
            }
            catch { }
        }

        internal static bool IsSharedSessionActive()
        {
#if ASHBY_DLL_PROXY
            return sharedSessionActive || IsGameRunning();
#else
            return sharedSessionActive;
#endif
        }

        private static void StartCleanupWatcher(int pid, string win64)
        {
            if (pid <= 0 || string.IsNullOrEmpty(win64)) return;
            try
            {
                string self = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = self;
                psi.Arguments = "--cleanup-wait " + pid + " \"" + win64 + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch { }
        }

        internal static InjectResult LaunchShared(string exePath, string win64)
        {
            if (IsGameRunning())
                return new InjectResult(false, "\u6e38\u620f\u6b63\u5728\u8fd0\u884c\uff0c\u8bf7\u5148\u9000\u51fa\u6e38\u620f\u540e\u518d\u542f\u52a8");
            CfTokenChoice chosen = null;
            lock (Sync)
            {
                CfPoolState st = LoadState();
                if (string.IsNullOrEmpty(st.selectedSub)) return new InjectResult(false, "\u672a\u9009\u62e9\u8d26\u53f7\uff0c\u8bf7\u5148\u5728\u8d26\u53f7\u5217\u8868\u4e2d\u9009\u62e9\u4e00\u4e2a\u8d26\u53f7");
                chosen = BestChoiceForSubLocked(st.selectedSub, LoadCloudCache(), LoadImports());
            }
            if (chosen == null || chosen.exp <= NowUnix() + 30)
                return new InjectResult(false, "\u6240\u9009\u8d26\u53f7\u7684\u51ed\u636e\u5df2\u8fc7\u671f\uff0c\u8bf7\u91cd\u65b0\u5bfc\u5165\u6216\u5237\u65b0\u4e91\u7aef\u8d26\u53f7");
            string livePath = LiveUserInfoPath(win64);
            byte[] oldLive = null;
            try { if (File.Exists(livePath)) oldLive = File.ReadAllBytes(livePath); } catch { oldLive = null; }
#if ASHBY_DLL_PROXY
            string statusPath = Path.Combine(win64, "cf-proxy-status.json");
            try { if (File.Exists(statusPath)) File.Delete(statusPath); } catch { }
            try
            {
                string dllPath = EnsureEmbeddedDll(win64);
                WriteDllConfig(win64, livePath);
                BackupLiveToken(livePath);
                ApplyTokenToLive(livePath, chosen.token);
                AppLog.Info("Using " + (chosen.source == "local" ? "local" : "cloud") + " account " + MaskSub(chosen.sub) + " with embedded proxy");
                InjectResult ir = Injector.LaunchAndInject(exePath, dllPath, statusPath, 12000);
                if (!ir.Ok)
                {
                    try { if (File.Exists(statusPath)) File.Delete(statusPath); } catch { }
                    RestoreLive(livePath, oldLive);
                    AppLog.Error("Injection failed: " + ir.Message);
                    return ir;
                }
                sharedSessionActive = true;
                int pid = ir.Pid;
                StartCleanupWatcher(pid, win64);
                Thread monitor = new Thread(delegate()
                {
                    try
                    {
                        if (pid > 0)
                        {
                            Process p = Process.GetProcessById(pid);
                            p.WaitForExit();
                        }
                        else
                        {
                            while (IsGameRunning()) Thread.Sleep(1500);
                        }
                    }
                    catch { }
                    finally
                    {
                        sharedSessionActive = false;
                        try { if (File.Exists(statusPath)) File.Delete(statusPath); } catch { }
                        AppLog.Info("Game exited; embedded proxy ended");
                    }
                });
                monitor.IsBackground = true;
                monitor.Start();
                ir.Message = "\u6ce8\u5165\u6210\u529f\uff0c\u6e38\u620f\u5df2\u542f\u52a8\uff08PID " + pid + "\uff09";
                return ir;
            }
            catch (Exception ex)
            {
                try { if (File.Exists(statusPath)) File.Delete(statusPath); } catch { }
                RestoreLive(livePath, oldLive);
                AppLog.Error("Launch failed: " + ex.Message);
                return new InjectResult(false, "\u542f\u52a8\u6e38\u620f\u5931\u8d25\uff1a" + ex.Message);
            }
#else
            CfLocalAuthProxy proxy = new CfLocalAuthProxy(chosen.token);
            try
            {
                proxy.Start();
            }
            catch (Exception ex)
            {
                AppLog.Error("Failed to start local auth proxy: " + ex.Message);
                return new InjectResult(false, "\u542f\u52a8\u672c\u673a\u8ba4\u8bc1\u8f6c\u53d1\u5931\u8d25\uff1a" + ex.Message);
            }
            try
            {
                string dllPath = EnsureEmbeddedDll(win64);
                WriteDllConfig(win64, "http://127.0.0.1:" + proxy.Port);
                BackupLiveToken(livePath);
                ApplyTokenToLive(livePath, chosen.token);
                AppLog.Info("Using " + (chosen.source == "local" ? "local" : "cloud") + " account " + MaskSub(chosen.sub) + " on local proxy port " + proxy.Port);
                InjectResult ir = Injector.LaunchAndInject(exePath, dllPath);
                if (!ir.Ok)
                {
                    proxy.Stop();
                    RestoreLive(livePath, oldLive);
                    AppLog.Error("Injection failed: " + ir.Message);
                    return ir;
                }
                lock (Sync)
                {
                    if (activeProxy != null) { try { activeProxy.Stop(); } catch { } }
                    activeProxy = proxy;
                }
                sharedSessionActive = true;
                int pid = ir.Pid;
                StartCleanupWatcher(pid, win64);
                Thread monitor = new Thread(delegate()
                {
                    try
                    {
                        if (pid > 0)
                        {
                            Process p = Process.GetProcessById(pid);
                            p.WaitForExit();
                        }
                        else
                        {
                            while (IsGameRunning()) Thread.Sleep(1500);
                        }
                    }
                    catch { }
                    finally
                    {
                        try { proxy.Stop(); } catch { }
                        lock (Sync) { if (object.ReferenceEquals(activeProxy, proxy)) activeProxy = null; }
                        sharedSessionActive = false;
                        AppLog.Info("Game exited; local auth proxy stopped");
                    }
                });
                monitor.IsBackground = true;
                monitor.Start();
                ir.Message = "\u6ce8\u5165\u6210\u529f\uff0c\u6e38\u620f\u5df2\u542f\u52a8\uff08PID " + pid + "\uff09";
                return ir;
            }
            catch (Exception ex)
            {
                proxy.Stop();
                RestoreLive(livePath, oldLive);
                AppLog.Error("Launch failed: " + ex.Message);
                return new InjectResult(false, "\u542f\u52a8\u6e38\u620f\u5931\u8d25\uff1a" + ex.Message);
            }
#endif
        }

    }

    internal sealed class CfLocalAuthProxy
    {
        private const string UpstreamHost = "83374.api.curseforge.com";
        private const string AuthUpstreamHost = "api.curseforge.com";
        private readonly string token;
        private TcpListener listener;
        private Thread acceptThread;
        private volatile bool running;
        public int Port { get; private set; }

        private static void DebugLog(string line)
        {
            try
            {
                string dir = Path.Combine(AppPaths.DataDir, "cf_accounts");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "proxy.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }

        public CfLocalAuthProxy(string token)
        {
            this.token = (token ?? "").Trim();
        }

        public void Start()
        {
            if (token.Length == 0) throw new Exception("token \u4e3a\u7a7a");
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            running = true;
            acceptThread = new Thread(AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Start();
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch { }
            listener = null;
        }

        private void AcceptLoop()
        {
            while (running)
            {
                TcpClient client = null;
                try { client = listener.AcceptTcpClient(); }
                catch { break; }
                try { ThreadPool.QueueUserWorkItem(delegate(object state) { HandleClient((TcpClient)state); }, client); }
                catch { try { client.Close(); } catch { } }
            }
        }

        private static byte[] ReadHeaders(NetworkStream ns, out byte[] extra, out int extraLen)
        {
            extra = new byte[0]; extraLen = 0;
            List<byte> buf = new List<byte>(1024);
            int state = 0;
            while (buf.Count < 65536)
            {
                int b = ns.ReadByte();
                if (b < 0) return null;
                buf.Add((byte)b);
                if ((state == 0 || state == 2) && b == 13) state++;
                else if ((state == 1 || state == 3) && b == 10) state++;
                else if (b == 13) state = 1; else state = 0;
                if (state == 4) break;
            }
            if (buf.Count < 4) return null;
            return buf.ToArray();
        }

        private void HandleClient(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 15000;
                client.SendTimeout = 30000;
                using (NetworkStream ns = client.GetStream())
                {
                    byte[] extra; int extraLen;
                    byte[] headerBytes = ReadHeaders(ns, out extra, out extraLen);
                    if (headerBytes == null) return;
                    string headerText = Encoding.ASCII.GetString(headerBytes, 0, headerBytes.Length - 4);
                    string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    string[] first = lines[0].Split(' ');
                    if (first.Length < 2) return;
                    string method = first[0].ToUpperInvariant();
                    string target = NormalizeTarget(first[1]);
                    Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int c = lines[i].IndexOf(':');
                        if (c <= 0) continue;
                        string k = lines[i].Substring(0, c).Trim();
                        string v = lines[i].Substring(c + 1).Trim();
                        if (headers.ContainsKey(k)) headers[k] = headers[k] + ", " + v; else headers[k] = v;
                    }
                    int contentLength = 0;
                    string cl;
                    if (headers.TryGetValue("Content-Length", out cl)) int.TryParse(cl, out contentLength);
                    if (contentLength < 0 || contentLength > 20971520) return;
                    byte[] body = new byte[contentLength];
                    int read = 0;
                    while (read < contentLength)
                    {
                        int n = ns.Read(body, read, contentLength - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read < contentLength) Array.Resize(ref body, read);
                    ForwardAndReply(ns, method, target, headers, body);
                }
            }
            catch { }
            finally { try { client.Close(); } catch { } }
        }

        private static void WriteAll(NetworkStream ns, byte[] data)
        {
            int off = 0;
            while (off < data.Length) { ns.Write(data, off, data.Length - off); off += data.Length - off; }
        }

        private static byte[] ReadUpstream(HttpWebResponse resp)
        {
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        private static string NormalizeTarget(string raw)
        {
            string target = (raw ?? "/").Trim();
            if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Uri u = new Uri(target);
                    target = u.PathAndQuery;
                }
                catch { target = "/"; }
            }
            while (target.StartsWith("//", StringComparison.Ordinal)) target = target.Substring(1);
            if (!target.StartsWith("/", StringComparison.Ordinal)) target = "/" + target;
            return target;
        }

        private void ForwardAndReply(NetworkStream clientStream, string method, string target, Dictionary<string, string> headers, byte[] body)
        {
            int status = 502;
            string statusDesc = "Bad Gateway";
            string contentType = "application/json";
            byte[] respBytes = Encoding.UTF8.GetBytes("{\"error\":\"local_auth_proxy_upstream_failed\"}");
            HttpWebResponse resp = null;
            string pathOnly = target;
            int q = pathOnly.IndexOf('?');
            if (q >= 0) pathOnly = pathOnly.Substring(0, q);
            bool isAuthPath = pathOnly.StartsWith("/v1/auth/", StringComparison.OrdinalIgnoreCase);
            bool useAuthHost = isAuthPath || pathOnly.StartsWith("/v2/users/me/premium-mods", StringComparison.OrdinalIgnoreCase);
            try
            {
                try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11; } catch { }
                string upstreamHost = useAuthHost ? AuthUpstreamHost : UpstreamHost;
                string upstream = "https://" + upstreamHost + target;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(upstream);
                req.Method = method;
                req.Timeout = 45000;
                req.ReadWriteTimeout = 45000;
                req.AllowAutoRedirect = false;
                req.KeepAlive = false;
                try { req.ServicePoint.Expect100Continue = false; } catch { }
                req.AutomaticDecompression = DecompressionMethods.None;
                string ua;
                if (headers.TryGetValue("User-Agent", out ua) && !string.IsNullOrEmpty(ua)) req.UserAgent = ua;
                string accept;
                if (headers.TryGetValue("Accept", out accept) && !string.IsNullOrEmpty(accept)) req.Accept = accept;
                string ctype;
                if (headers.TryGetValue("Content-Type", out ctype) && !string.IsNullOrEmpty(ctype)) req.ContentType = ctype;
                string referer;
                if (headers.TryGetValue("Referer", out referer) && !string.IsNullOrEmpty(referer)) { try { req.Referer = referer; } catch { } }
                foreach (KeyValuePair<string, string> kv in headers)
                {
                    string lk = kv.Key.ToLowerInvariant();
                    if (lk == "host" || lk == "connection" || lk == "proxy-connection" || lk == "content-length" || lk == "content-type"
                        || lk == "accept" || lk == "user-agent" || lk == "referer" || lk == "authorization" || lk == "accept-encoding"
                        || lk == "transfer-encoding" || lk == "expect" || lk == "if-none-match" || lk == "if-modified-since") continue;
                    try { req.Headers[kv.Key] = kv.Value; } catch { }
                }
                string inm, ims;
                if (headers.TryGetValue("If-None-Match", out inm) && !string.IsNullOrEmpty(inm)) { try { req.Headers["If-None-Match"] = inm; } catch { } }
                if (headers.TryGetValue("If-Modified-Since", out ims) && !string.IsNullOrEmpty(ims)) { try { req.Headers["If-Modified-Since"] = ims; } catch { } }
                req.Headers["Authorization"] = "Bearer " + token;
                if (body != null && body.Length > 0)
                {
                    req.ContentLength = body.Length;
                    using (Stream rs = req.GetRequestStream()) rs.Write(body, 0, body.Length);
                }
                else if (method == "POST" || method == "PUT" || method == "PATCH")
                {
                    req.ContentLength = 0;
                }
                try
                {
                    resp = (HttpWebResponse)req.GetResponse();
                }
                catch (WebException we)
                {
                    resp = we.Response as HttpWebResponse;
                    if (resp == null) throw;
                }
                status = (int)resp.StatusCode;
                statusDesc = resp.StatusDescription;
                if (string.IsNullOrEmpty(statusDesc)) statusDesc = "OK";
                contentType = resp.ContentType;
                if (string.IsNullOrEmpty(contentType)) contentType = "application/json";
                respBytes = ReadUpstream(resp);
                if (pathOnly.EndsWith("/v1/auth/external", StringComparison.OrdinalIgnoreCase) && status >= 200 && status < 300)
                {
                    bool replaced = false;
                    try
                    {
                        string respText = Encoding.UTF8.GetString(respBytes).TrimStart('\uFEFF');
                        object obj = new JavaScriptSerializer().DeserializeObject(respText);
                        if (ReplaceAuthTokenRecursive(obj, token)) replaced = true;
                        if (replaced)
                        {
                            respBytes = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(obj));
                            AppLog.Info("Auth proxy replaced local account token");
                        }
                        else
                        {
                            List<string> keys = new List<string>();
                            CollectKeyPaths(obj, "", keys, 0);
                            DebugLog("auth/external 200 but authToken missing; keys=" + string.Join(",", keys.ToArray()));
                        }
                    }
                    catch (Exception ex) { AppLog.Warn("Token replacement failed; using unified Authorization: " + ex.Message); }
                    DebugLog(method + " " + pathOnly + " -> " + status + " replacedAuthToken=" + replaced + " host=" + upstreamHost);
                }
                else if (isAuthPath || pathOnly.Equals("/v1/users/me", StringComparison.OrdinalIgnoreCase)
                    || pathOnly.IndexOf("premium-mods", StringComparison.OrdinalIgnoreCase) >= 0 || status >= 400)
                {
                    DebugLog(method + " " + pathOnly + " -> " + status + " host=" + upstreamHost);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Proxy request failed " + method + " " + target + ": " + ex.Message);
                DebugLog(method + " " + target + " proxy error: " + ex.Message);
                status = 502; statusDesc = "Bad Gateway"; contentType = "application/json";
                respBytes = Encoding.UTF8.GetBytes("{\"error\":\"local_auth_proxy_upstream_failed\"}");
            }
            finally { try { if (resp != null) resp.Close(); } catch { } }

            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(statusDesc).Append("\r\n");
                sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
                sb.Append("Content-Length: ").Append(respBytes.Length).Append("\r\n");
                sb.Append("Connection: close\r\n\r\n");
                byte[] head = Encoding.ASCII.GetBytes(sb.ToString());
                WriteAll(clientStream, head);
                if (method != "HEAD" && respBytes.Length > 0) WriteAll(clientStream, respBytes);
            }
            catch { }
        }

        private static void CollectKeyPaths(object obj, string prefix, List<string> keys, int depth)
        {
            if (keys.Count >= 60 || depth > 4) return;
            Dictionary<string, object> d = obj as Dictionary<string, object>;
            if (d != null)
            {
                foreach (KeyValuePair<string, object> kv in d)
                {
                    string p = prefix.Length == 0 ? kv.Key : prefix + "." + kv.Key;
                    keys.Add(p);
                    if (kv.Value is Dictionary<string, object> || kv.Value is object[] || kv.Value is ArrayList)
                        CollectKeyPaths(kv.Value, p, keys, depth + 1);
                    if (keys.Count >= 60) return;
                }
            }
            else if (obj is object[])
            {
                object[] arr = (object[])obj;
                for (int i = 0; i < arr.Length && i < 3; i++) CollectKeyPaths(arr[i], prefix + "[]", keys, depth + 1);
            }
            else if (obj is ArrayList)
            {
                ArrayList arr = (ArrayList)obj;
                for (int i = 0; i < arr.Count && i < 3; i++) CollectKeyPaths(arr[i], prefix + "[]", keys, depth + 1);
            }
        }

        private static bool ReplaceAuthTokenRecursive(object obj, string token)
        {
            bool changed = false;
            Dictionary<string, object> d = obj as Dictionary<string, object>;
            if (d != null)
            {
                List<string> keys = new List<string>(d.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    string k = keys[i];
                    if (string.Equals(k, "authToken", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(k, "auth_token", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(k, "token", StringComparison.OrdinalIgnoreCase))
                    {
                        d[k] = token;
                        changed = true;
                    }
                    else if (d[k] is Dictionary<string, object> || d[k] is object[] || d[k] is ArrayList)
                    {
                        if (ReplaceAuthTokenRecursive(d[k], token)) changed = true;
                    }
                }
            }
            else if (obj is object[])
            {
                object[] arr = (object[])obj;
                for (int i = 0; i < arr.Length; i++) if (ReplaceAuthTokenRecursive(arr[i], token)) changed = true;
            }
            else if (obj is ArrayList)
            {
                ArrayList arr = (ArrayList)obj;
                for (int i = 0; i < arr.Count; i++) if (ReplaceAuthTokenRecursive(arr[i], token)) changed = true;
            }
            return changed;
        }
    }
}
