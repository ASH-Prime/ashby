using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace AshbyApp
{
    internal sealed class CfOwnedMod
    {
        public int id;
        public string name = "";
        public string logo = "";
        public int duplicateCount;
    }

    internal static class CfModsClient
    {
        private const string ApiBase = "https://api.curseforge.com";
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, List<CfOwnedMod>> Cache = new Dictionary<string, List<CfOwnedMod>>();

        private static string ApiKey()
        {
            string key = (Environment.GetEnvironmentVariable("CURSEFORGE_API_KEY") ?? "").Trim();
            if (key.Length == 0) throw new Exception("\u7f3a\u5c11 CurseForge API Key\uff0c\u8bf7\u8bbe\u7f6e\u73af\u5883\u53d8\u91cf CURSEFORGE_API_KEY");
            return key;
        }

        internal static List<CfOwnedMod> GetOwnedMods(string token, bool force)
        {
            token = (token ?? "").Trim();
            if (token.Length == 0) throw new Exception("\u8d26\u53f7\u51ed\u636e\u4e3a\u7a7a");
            lock (Sync)
            {
                List<CfOwnedMod> hit;
                if (!force && Cache.TryGetValue(token, out hit))
                {
                    return Clone(hit);
                }
            }
            if (!force)
            {
                List<CfOwnedMod> disk = LoadDiskCache(token);
                if (disk != null)
                {
                    lock (Sync) { Cache[token] = disk; }
                    return Clone(disk);
                }
            }
            List<CfOwnedMod> fresh = Fetch(token);
            lock (Sync) { Cache[token] = fresh; }
            SaveDiskCache(token, fresh);
            return Clone(fresh);
        }

        private static List<CfOwnedMod> Clone(List<CfOwnedMod> src)
        {
            List<CfOwnedMod> list = new List<CfOwnedMod>();
            if (src == null) return list;
            for (int i = 0; i < src.Count; i++)
            {
                CfOwnedMod m = src[i];
                CfOwnedMod c = new CfOwnedMod();
                c.id = m.id; c.name = m.name; c.logo = m.logo;
                list.Add(c);
            }
            return list;
        }

        private static List<CfOwnedMod> Fetch(string token)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = 32 * 1024 * 1024;
            string premium = HttpGet(ApiBase + "/v2/users/me/premium-mods", token);
            Dictionary<string, object> root = js.DeserializeObject(premium) as Dictionary<string, object>;
            Dictionary<string, object> data = GetDict(root, "data");
            List<object> owned = GetList(data, "ownedMods");
            List<int> ids = new List<int>();
            HashSet<int> seen = new HashSet<int>();
            for (int i = 0; i < owned.Count; i++)
            {
                int id = ToInt(owned[i]);
                if (id > 0 && seen.Add(id)) ids.Add(id);
            }
            List<CfOwnedMod> result = new List<CfOwnedMod>();
            if (ids.Count == 0) return result;
            Dictionary<int, CfOwnedMod> details = new Dictionary<int, CfOwnedMod>();
            for (int start = 0; start < ids.Count; start += 100)
            {
                List<int> chunk = ids.GetRange(start, Math.Min(100, ids.Count - start));
                StringBuilder body = new StringBuilder("{\"modIds\":[");
                for (int i = 0; i < chunk.Count; i++) { if (i > 0) body.Append(','); body.Append(chunk[i]); }
                body.Append("]}");
                string text = HttpPost(ApiBase + "/v1/mods", body.ToString(), token);
                Dictionary<string, object> r = js.DeserializeObject(text) as Dictionary<string, object>;
                List<object> arr = GetList(r, "data");
                for (int i = 0; i < arr.Count; i++)
                {
                    Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                    if (item == null) continue;
                    CfOwnedMod mod = new CfOwnedMod();
                    mod.id = ToInt(GetValue(item, "id"));
                    mod.name = Str(GetValue(item, "name"));
                    string logo = "";
                    Dictionary<string, object> logoObj = GetValue(item, "logo") as Dictionary<string, object>;
                    if (logoObj != null) logo = Str(GetValue(logoObj, "url"));
                    if (logo.Length == 0) logo = Str(GetValue(item, "thumbnailUrl"));
                    mod.logo = logo;
                    if (mod.id > 0) details[mod.id] = mod;
                }
            }
            for (int i = 0; i < ids.Count; i++)
            {
                CfOwnedMod mod;
                if (details.TryGetValue(ids[i], out mod)) result.Add(mod);
                else { CfOwnedMod fallback = new CfOwnedMod(); fallback.id = ids[i]; fallback.name = "MOD " + ids[i]; result.Add(fallback); }
            }
            return result;
        }

        private static string HttpGet(string url, string token)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;
            req.UserAgent = "Ashby/1.0";
            req.Headers["Authorization"] = "Bearer " + token;
            req.Headers["x-api-key"] = ApiKey();
            req.Headers["x-platform"] = "windows";
            req.Accept = "application/json";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static string HttpPost(string url, string body, string token)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.Timeout = 20000;
            req.ReadWriteTimeout = 20000;
            req.UserAgent = "Ashby/1.0";
            req.ContentType = "application/json";
            req.Headers["Authorization"] = "Bearer " + token;
            req.Headers["x-api-key"] = ApiKey();
            req.Headers["x-platform"] = "windows";
            req.Accept = "application/json";
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            req.ContentLength = bytes.Length;
            using (Stream s = req.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static object GetValue(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v;
            return null;
        }
        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key) { return GetValue(d, key) as Dictionary<string, object>; }
        private const long CacheTtlSeconds = 24 * 3600;

        private static string CacheFilePath(string token)
        {
            try
            {
                string dir = Path.Combine(AppPaths.DataDir, "mods_cache");
                Directory.CreateDirectory(dir);
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(token));
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    return Path.Combine(dir, sb.ToString() + ".json");
                }
            }
            catch { return null; }
        }

        private static List<CfOwnedMod> LoadDiskCache(string token)
        {
            try
            {
                string file = CacheFilePath(token);
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 16 * 1024 * 1024;
                Dictionary<string, object> root = js.DeserializeObject(File.ReadAllText(file, Encoding.UTF8)) as Dictionary<string, object>;
                if (root == null) return null;
                object saved = GetValue(root, "savedAt");
                long savedAt = saved == null ? 0 : Convert.ToInt64(saved);
                long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                if (savedAt <= 0 || now - savedAt > CacheTtlSeconds || now < savedAt - 300) return null;
                List<object> arr = GetList(root, "mods");
                List<CfOwnedMod> list = new List<CfOwnedMod>();
                for (int i = 0; i < arr.Count; i++)
                {
                    Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                    if (item == null) continue;
                    CfOwnedMod m = new CfOwnedMod();
                    m.id = ToInt(GetValue(item, "id"));
                    m.name = Str(GetValue(item, "name"));
                    m.logo = Str(GetValue(item, "logo"));
                    if (m.id > 0) list.Add(m);
                }
                return list;
            }
            catch { return null; }
        }

        private static void SaveDiskCache(string token, List<CfOwnedMod> mods)
        {
            try
            {
                string file = CacheFilePath(token);
                if (string.IsNullOrEmpty(file)) return;
                List<object> arr = new List<object>();
                for (int i = 0; i < mods.Count; i++)
                {
                    Dictionary<string, object> item = new Dictionary<string, object>();
                    item["id"] = mods[i].id; item["name"] = mods[i].name; item["logo"] = mods[i].logo;
                    arr.Add(item);
                }
                Dictionary<string, object> root = new Dictionary<string, object>();
                root["savedAt"] = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
                root["mods"] = arr;
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 16 * 1024 * 1024;
                File.WriteAllText(file, js.Serialize(root), new UTF8Encoding(false));
            }
            catch { }
        }
        private static List<object> GetList(Dictionary<string, object> d, string key)
        {
            object v = GetValue(d, key);
            List<object> list = new List<object>();
            if (v == null) return list;
            List<object> typed = v as List<object>;
            if (typed != null) return typed;
            object[] arr = v as object[];
            if (arr != null) { list.AddRange(arr); return list; }
            System.Collections.IEnumerable en = v as System.Collections.IEnumerable;
            if (en != null && !(v is string)) { foreach (object o in en) list.Add(o); }
            return list;
        }
        private static string Str(object o) { return o == null ? "" : Convert.ToString(o); }
        private static int ToInt(object o) { try { return o == null ? 0 : Convert.ToInt32(o); } catch { return 0; } }
    }
}