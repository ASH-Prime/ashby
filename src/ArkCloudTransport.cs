
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace AshbyApp
{
    internal sealed class CloudFile
    {
        public string Id = "";
        public string Name = "";
        public string Time = "";
        public string Size = "";
        public string UserId = "";
    }

    internal static class LanzouCloud
    {
        public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/128.0.0.0 Safari/537.36";

        private static string LzGet(string url, string referer)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UserAgent;
            req.Timeout = 20000; req.ReadWriteTimeout = 20000;
            req.AllowAutoRedirect = true;
            if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static string LzPost(string url, string referer, string form)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.UserAgent = UserAgent;
            req.Timeout = 20000; req.ReadWriteTimeout = 20000;
            req.ContentType = "application/x-www-form-urlencoded; charset=UTF-8";
            req.Accept = "application/json, text/javascript, */*; q=0.01";
            req.Headers["X-Requested-With"] = "XMLHttpRequest";
            if (!string.IsNullOrEmpty(referer)) req.Referer = referer;
            byte[] data = Encoding.UTF8.GetBytes(form);
            req.ContentLength = data.Length;
            using (Stream rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        internal static List<CloudFile> ListFiles(string shareUrl, string pwd)
        {
            List<CloudFile> result = new List<CloudFile>();
            string html = LzGet(shareUrl, null);
            Match mfid = Regex.Match(html, @"'fid'\s*:\s*'?(\d+)'?");
            Match muid = Regex.Match(html, @"'uid'\s*:\s*'(\d+)'");
            Match mpuid = Regex.Match(html, @"'puid'\s*:\s*'([^']+)'");
            if (!mfid.Success || !muid.Success || !mpuid.Success) throw new Exception("\u5206\u4eab\u9875\u7ed3\u6784\u89e3\u6790\u5931\u8d25");
            string fid = mfid.Groups[1].Value, uid = muid.Groups[1].Value, puid = mpuid.Groups[1].Value;
            string tVal = "", kVal = "";
            foreach (string key in new string[] { "t", "k" })
            {
                string v = null;
                Match lit = Regex.Match(html, "'" + key + @"'\s*:\s*'([^']*)'");
                if (lit.Success) v = lit.Groups[1].Value;
                else
                {
                    Match mv = Regex.Match(html, "'" + key + @"'\s*:\s*([A-Za-z_]\w*)");
                    if (mv.Success)
                    {
                        Match mval = Regex.Match(html, @"var\s+" + Regex.Escape(mv.Groups[1].Value) + @"\s*=\s*'([^']*)'");
                        if (mval.Success) v = mval.Groups[1].Value;
                    }
                }
                if (v == null) v = "";
                if (key == "t") tVal = v; else kVal = v;
            }
            string api = "https://apifile2.woozooo.com/ajaxfolder.php?file=" + fid;
            JavaScriptSerializer js = new JavaScriptSerializer();
            for (int pg = 1; pg <= 10; pg++)
            {
                string form = "lx=2&fid=" + fid + "&uid=" + uid + "&puid=" + Uri.EscapeDataString(puid)
                    + "&pg=" + pg + "&rep=0&t=" + Uri.EscapeDataString(tVal) + "&k=" + Uri.EscapeDataString(kVal)
                    + "&up=1&ls=1&pwd=" + Uri.EscapeDataString(pwd);
                string txt = LzPost(api, shareUrl, form);
                Dictionary<string, object> d = null;
                try { d = js.Deserialize<Dictionary<string, object>>(txt); } catch { d = null; }
                string zt = null;
                if (d != null && d.ContainsKey("zt")) zt = Convert.ToString(d["zt"]);
                else
                {
                    Match mz = Regex.Match(txt ?? "", "\"zt\"\\s*:\\s*\"?(\\d+)\"?");
                    if (mz.Success) zt = mz.Groups[1].Value;
                }
                if (zt == null) throw new Exception("\u5206\u4eab\u63a5\u53e3\u8fd4\u56de\u5f02\u5e38");
                if (zt == "3") throw new Exception("\u5206\u4eab\u5bc6\u7801\u4e0d\u6b63\u786e");
                if (zt == "2") break;
                if (zt != "1") throw new Exception(d != null && d.ContainsKey("info") ? Convert.ToString(d["info"]) : "\u83b7\u53d6\u6587\u4ef6\u5217\u8868\u5931\u8d25");
                IList arr = (d != null && d.ContainsKey("text")) ? d["text"] as IList : null;
                if (arr == null)
                {
                    List<CloudFile> rx = new List<CloudFile>();
                    foreach (Match mo in Regex.Matches(txt ?? "", "\\{[^{}]*\"id\"[^{}]*\\}"))
                    {
                        string jo = mo.Value;
                        Match mid = Regex.Match(jo, "\"id\"\\s*:\\s*\"?(-?[0-9a-zA-Z]+)\"?");
                        if (!mid.Success) continue;
                        string jid = mid.Groups[1].Value;
                        if (jid == "-1") continue;
                        Match mnm = Regex.Match(jo, "\"name_all\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
                        CloudFile lf = new CloudFile();
                        lf.Id = jid;
                        lf.Name = mnm.Success ? WebUtility.HtmlDecode(Regex.Replace(mnm.Groups[1].Value, "<[^>]+>", "")).Trim() : "";
                        Match mtm = Regex.Match(jo, "\"time\"\\s*:\\s*\"([^\"]*)\"");
                        lf.Time = mtm.Success ? mtm.Groups[1].Value : "";
                        rx.Add(lf);
                    }
                    result.AddRange(rx);
                    break;
                }
                int cnt = 0;
                foreach (object o in arr)
                {
                    cnt++;
                    Dictionary<string, object> it = o as Dictionary<string, object>;
                    if (it == null) continue;
                    string id = it.ContainsKey("id") ? Convert.ToString(it["id"]) : "";
                    if (id == "-1" || id.Length == 0) continue;
                    CloudFile lf = new CloudFile();
                    lf.Id = id;
                    lf.Name = WebUtility.HtmlDecode(Regex.Replace(it.ContainsKey("name_all") ? Convert.ToString(it["name_all"]) : "", "<[^>]+>", "")).Trim();
                    lf.Time = it.ContainsKey("time") ? Convert.ToString(it["time"]) : "";
                    lf.Size = it.ContainsKey("size") ? Convert.ToString(it["size"]) : "";
                    result.Add(lf);
                }
                if (cnt < 50) break;
            }
            return result;
        }

        private static string SolveAcwScV2(string arg1)
        {
            int[] pos = new int[] { 0xf, 0x23, 0x1d, 0x18, 0x21, 0x10, 0x1, 0x26, 0xa, 0x9, 0x13, 0x1f, 0x28, 0x1b, 0x16, 0x17, 0x19, 0xd, 0x6, 0xb, 0x27, 0x12, 0x14, 0x8, 0xe, 0x15, 0x20, 0x1a, 0x2, 0x1e, 0x7, 0x4, 0x11, 0x5, 0x3, 0x1c, 0x22, 0x25, 0xc, 0x24 };
            string mask = "3000176000856006061501533003690027800375";
            StringBuilder sb = new StringBuilder();
            foreach (int p in pos)
            {
                int idx = p - 1;
                if (arg1 != null && idx >= 0 && idx < arg1.Length) sb.Append(arg1[idx]);
            }
            string s = sb.ToString();
            StringBuilder res = new StringBuilder();
            int n = Math.Min(s.Length, mask.Length);
            for (int i = 0; i + 1 < n; i += 2)
            {
                int x = Convert.ToInt32(s.Substring(i, 2), 16) ^ Convert.ToInt32(mask.Substring(i, 2), 16);
                res.Append(x.ToString("x2"));
            }
            return res.ToString();
        }

        private static string ResolveDirectUrl(string dlink, string shareUrl)
        {
            Uri du = new Uri(dlink);
            CookieContainer cc = new CookieContainer();
            try { cc.Add(new Uri(du.Scheme + "://" + du.Host + "/"), new Cookie("down_ip", "1", "/")); } catch { }
            for (int attempt = 0; attempt < 4; attempt++)
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(dlink);
                req.Method = "GET";
                req.UserAgent = UserAgent;
                req.Accept = "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,image/apng,*/*;q=0.8";
                req.AllowAutoRedirect = false;
                req.Timeout = 30000; req.ReadWriteTimeout = 30000;
                req.CookieContainer = cc;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                try { req.Headers.Add("Accept-Language", "zh-CN,zh;q=0.9"); } catch { }
                try { req.Headers.Add("Upgrade-Insecure-Requests", "1"); } catch { }
                try
                {
                    req.Headers.Add("Sec-Fetch-Dest", "document");
                    req.Headers.Add("Sec-Fetch-Mode", "navigate");
                    req.Headers.Add("Sec-Fetch-Site", "none");
                    req.Headers.Add("Sec-Fetch-User", "?1");
                }
                catch { }
                req.Headers.Add("X-Requested-With", "mark.via");
                HttpWebResponse resp = null;
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException wex)
                {
                    resp = wex.Response as HttpWebResponse;
                    if (resp == null) throw new Exception("\u4e0b\u8f7d\u9a8c\u8bc1\u5931\u8d25\uff1a" + wex.Message);
                }
                using (resp)
                {
                    int code = (int)resp.StatusCode;
                    if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                    {
                        string loc = resp.Headers["Location"];
                        if (!string.IsNullOrEmpty(loc)) return new Uri(du, loc).AbsoluteUri;
                    }
                    string ctype = resp.ContentType ?? "";
                    if (ctype.IndexOf("html", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string body;
                        using (Stream rs = resp.GetResponseStream())
                        using (StreamReader sr = new StreamReader(rs, Encoding.UTF8))
                            body = sr.ReadToEnd();
                        Match marg = Regex.Match(body ?? "", @"arg1\s*=\s*['""]([0-9A-Fa-f]+)['""]");
                        if (marg.Success)
                        {
                            string ck = SolveAcwScV2(marg.Groups[1].Value);
                            string ckHost = du.Host;
                            try { cc.Add(new Uri(du.Scheme + "://" + ckHost + "/"), new Cookie("acw_sc__v2", ck, "/")); } catch { }
                            try
                            {
                                int dot = ckHost.LastIndexOf('.');
                                if (dot > 0) cc.Add(new Cookie("acw_sc__v2", ck, "/", "." + ckHost.Substring(dot + 1)));
                            }
                            catch { }
                            continue;
                        }
                        throw new Exception("\u4e0b\u8f7d\u9a8c\u8bc1\u672a\u901a\u8fc7\uff0c\u8bf7\u7a0d\u540e\u91cd\u8bd5");
                    }
                    return dlink;
                }
            }
            throw new Exception("\u4e0b\u8f7d\u9a8c\u8bc1\u8d85\u65f6\uff0c\u8bf7\u7a0d\u540e\u91cd\u8bd5");
        }

        internal static byte[] DownloadSmallFile(string shareUrl, string pwd, string fileId, string fileName, int maxBytes)
        {
            string dir = Path.Combine(Path.GetTempPath(), "ARKSA-Announcement", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string save = DownloadFile(shareUrl, pwd, fileId, fileName, null, 1, dir);
                FileInfo fi = new FileInfo(save);
                if (fi.Length > maxBytes) throw new Exception("\u6587\u4ef6\u8d85\u8fc7\u5927\u5c0f\u9650\u5236");
                return File.ReadAllBytes(save);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        internal static string DownloadFile(string shareUrl, string pwd, string fileId, string fileName, Action<int> onProgress)
        {
            return DownloadFile(shareUrl, pwd, fileId, fileName, onProgress, 1024, null);
        }

        internal static string DownloadFile(string shareUrl, string pwd, string fileId, string fileName, Action<int> onProgress, int minBytes, string customDir)
        {
            string host = new Uri(shareUrl).GetLeftPart(UriPartial.Authority);
            string pageUrl = host + "/" + fileId;
            string page = LzGet(pageUrl, shareUrl);
            string dlink = null;
            Match mif = Regex.Match(page, @"<iframe\b[^>]*\bsrc\s*=\s*['""]([^'""]+)['""]", RegexOptions.IgnoreCase);
            if (mif.Success)
            {
                string iframeSrc = WebUtility.HtmlDecode(mif.Groups[1].Value).Trim();
                if (iframeSrc.StartsWith("//", StringComparison.Ordinal)) iframeSrc = "https:" + iframeSrc;
                else if (!iframeSrc.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    iframeSrc = host + (iframeSrc.StartsWith("/", StringComparison.Ordinal) ? "" : "/") + iframeSrc;
                string iframeHtml = "";
                try { iframeHtml = LzGet(iframeSrc, pageUrl); } catch { iframeHtml = ""; }
                if (!string.IsNullOrEmpty(iframeHtml))
                {
                    Match ms2 = Regex.Match(iframeHtml, @"wp_sign\s*=\s*['""]([^'""]+)['""]");
                    if (!ms2.Success) ms2 = Regex.Match(iframeHtml, @"['""`]?sign['""`]?\s*[:=]\s*['""`]([^'""`]+)['""`]");
                    Match mad = Regex.Match(iframeHtml, @"ajaxdata\s*=\s*['""]([^'""]*)['""]");
                    Match ma2 = Regex.Match(iframeHtml, @"url\s*:\s*['""]([^'""]*ajaxfiles\.php[^'""]*)['""]");
                    if (ms2.Success && ma2.Success)
                    {
                        string ajaxdata = mad.Success ? mad.Groups[1].Value : "";
                        string api2 = ma2.Groups[1].Value;
                        if (!api2.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                            api2 = host + (api2.StartsWith("/", StringComparison.Ordinal) ? "" : "/") + api2;
                        string form2 = "action=downprocess&websignkey=" + Uri.EscapeDataString(ajaxdata)
                            + "&signs=" + Uri.EscapeDataString(ajaxdata)
                            + "&sign=" + Uri.EscapeDataString(ms2.Groups[1].Value) + "&websign=&kd=1&ves=1";
                        string jr2 = LzPost(api2, iframeSrc, form2);
                        Dictionary<string, object> d2 = null;
                        try { d2 = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(jr2); } catch { d2 = null; }
                        string zt2 = null, dom2 = null, url2 = null;
                        if (d2 != null && d2.ContainsKey("zt"))
                        {
                            zt2 = Convert.ToString(d2["zt"]);
                            dom2 = d2.ContainsKey("dom") ? Convert.ToString(d2["dom"]) : null;
                            url2 = d2.ContainsKey("url") ? Convert.ToString(d2["url"]) : null;
                        }
                        else
                        {
                            Match mz2 = Regex.Match(jr2 ?? "", "\"zt\"\\s*:\\s*\"?(\\d+)\"?");
                            if (mz2.Success) zt2 = mz2.Groups[1].Value;
                            Match md2b = Regex.Match(jr2 ?? "", "\"dom\"\\s*:\\s*\"([^\"]+)\"");
                            if (md2b.Success) dom2 = md2b.Groups[1].Value;
                            Match mu2b = Regex.Match(jr2 ?? "", "\"url\"\\s*:\\s*\"([^\"]+)\"");
                            if (mu2b.Success) url2 = mu2b.Groups[1].Value;
                        }
                        if (zt2 == "1" && !string.IsNullOrEmpty(dom2) && !string.IsNullOrEmpty(url2))
                            dlink = dom2.TrimEnd('/') + "/file/" + url2.TrimStart('/');
                    }
                }
            }
            if (dlink == null)
            {
                string sign = null;
                Match ms = Regex.Match(page, @"['""`]?sign['""`]?\s*[:=]\s*['""`]([^'""`]+)['""`]");
                if (ms.Success) sign = ms.Groups[1].Value;
                Match md = Regex.Match(page, @"https?://[^'""\s<>]+\.(?:exe|zip|json|png|jpg|jpeg|webp|gif|bmp|txt)(?:\?[^'""\s<>]*)?", RegexOptions.IgnoreCase);
                if (sign != null && page.IndexOf("downprocess", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string api = host + "/ajaxm.php";
                    Match ma = Regex.Match(page, @"url\s*:\s*['""]([^'""]*ajaxm\.php[^'""]*)['""]");
                    if (ma.Success)
                    {
                        string u = ma.Groups[1].Value;
                        api = u.StartsWith("http") ? u : host + (u.StartsWith("/") ? "" : "/") + u;
                    }
                    string form = "action=downprocess&websign=&websignkey=&sign=" + Uri.EscapeDataString(sign)
                        + "&pwd=" + Uri.EscapeDataString(pwd) + "&kd=1";
                    string jr = LzPost(api, shareUrl, form);
                    Dictionary<string, object> d = null;
                    try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(jr); } catch { d = null; }
                    string zt = null, dom = null, url = null, inf = null;
                    if (d != null && d.ContainsKey("zt"))
                    {
                        zt = Convert.ToString(d["zt"]);
                        dom = d.ContainsKey("dom") ? Convert.ToString(d["dom"]) : null;
                        url = d.ContainsKey("url") ? Convert.ToString(d["url"]) : null;
                        inf = d.ContainsKey("inf") ? Convert.ToString(d["inf"]) : null;
                    }
                    else
                    {
                        Match mz = Regex.Match(jr ?? "", "\"zt\"\\s*:\\s*\"?(\\d+)\"?");
                        if (mz.Success) zt = mz.Groups[1].Value;
                        Match md2 = Regex.Match(jr ?? "", "\"dom\"\\s*:\\s*\"([^\"]+)\"");
                        if (md2.Success) dom = md2.Groups[1].Value;
                        Match mu2 = Regex.Match(jr ?? "", "\"url\"\\s*:\\s*\"([^\"]+)\"");
                        if (mu2.Success) url = mu2.Groups[1].Value;
                        Match mi2 = Regex.Match(jr ?? "", "\"(?:inf|info)\"\\s*:\\s*\"([^\"]*)\"");
                        if (mi2.Success) inf = mi2.Groups[1].Value;
                    }
                    if (zt != "1" || string.IsNullOrEmpty(dom) || string.IsNullOrEmpty(url))
                        throw new Exception(string.IsNullOrEmpty(inf) ? "\u4e0b\u8f7d\u5730\u5740\u83b7\u53d6\u5931\u8d25" : inf);
                    dlink = dom.TrimEnd('/') + "/file/" + url.TrimStart('/');
                }
                else if (md.Success) dlink = md.Value;
            }
            if (dlink == null) throw new Exception("\u6ca1\u6709\u4ece\u6587\u4ef6\u9875\u89e3\u6790\u5230\u4e0b\u8f7d\u5730\u5740");
            string finalUrl = ResolveDirectUrl(dlink, shareUrl);
            string updDir = string.IsNullOrEmpty(customDir) ? Path.Combine(Path.GetTempPath(), "ARKSA-Update") : customDir;
            Directory.CreateDirectory(updDir);
            string ext = Path.GetExtension(fileName ?? "");
            if (string.IsNullOrEmpty(ext)) ext = ".zip";
            string save = Path.Combine(updDir, "download" + ext);
            if (File.Exists(save)) File.Delete(save);
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(finalUrl);
            req.UserAgent = UserAgent;
            req.Referer = dlink;
            req.Timeout = 30000; req.ReadWriteTimeout = 30000;
            req.AllowAutoRedirect = true;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (FileStream fs = new FileStream(save, FileMode.Create, FileAccess.Write))
            {
                CopyStreamWithProgress(s, fs, resp.ContentLength, onProgress);
            }
            if (!File.Exists(save) || new FileInfo(save).Length < minBytes) throw new Exception("\u4e0b\u8f7d\u5230\u7684\u6587\u4ef6\u65e0\u6548");
            return save;
        }

        internal static void CopyStreamWithProgress(Stream src, Stream dst, long total, Action<int> onProgress)
        {
            int lastPct = -1;
            if (onProgress != null) { try { onProgress(0); lastPct = 0; } catch { } }
            byte[] buf = new byte[65536]; int n; long read = 0;
            while ((n = src.Read(buf, 0, buf.Length)) > 0)
            {
                dst.Write(buf, 0, n);
                read += n;
                if (onProgress != null)
                {
                    int pct = total > 0 ? (int)Math.Min(99L, read * 100L / total) : 0;
                    if (pct != lastPct)
                    {
                        lastPct = pct;
                        try { onProgress(pct); } catch { }
                    }
                }
            }
            if (onProgress != null) { try { onProgress(100); } catch { } }
        }

        internal static DateTime ParseLzTime(string s)
        {
            try
            {
                if (string.IsNullOrEmpty(s)) return DateTime.MinValue;
                s = s.Trim();
                DateTime now = DateTime.Now;
                if (s.IndexOf("\u521a\u521a", StringComparison.Ordinal) >= 0) return now.Date;
                Match m = Regex.Match(s, "(\\d+)\\s*\u79d2\u524d");
                if (m.Success) return now.AddSeconds(-int.Parse(m.Groups[1].Value)).Date;
                m = Regex.Match(s, "(\\d+)\\s*\u5206\u949f\u524d");
                if (m.Success) return now.AddMinutes(-int.Parse(m.Groups[1].Value)).Date;
                m = Regex.Match(s, "(\\d+)\\s*\u5c0f\u65f6\u524d");
                if (m.Success) return now.AddHours(-int.Parse(m.Groups[1].Value)).Date;
                m = Regex.Match(s, "(\\d+)\\s*\u5929\u524d");
                if (m.Success) return now.AddDays(-int.Parse(m.Groups[1].Value)).Date;
                if (s.StartsWith("\u6628\u5929", StringComparison.Ordinal)) return now.Date.AddDays(-1);
                if (s.StartsWith("\u524d\u5929", StringComparison.Ordinal)) return now.Date.AddDays(-2);
                if (s.StartsWith("\u4eca\u5929", StringComparison.Ordinal)) return now.Date;
                DateTime exact;
                if (DateTime.TryParse(s, out exact)) return exact.Date;
                string[] p = s.Split('-');
                if (p.Length >= 2)
                {
                    int mo, d;
                    if (int.TryParse(p[0], out mo) && int.TryParse(p[1], out d))
                    {
                        int yr = now.Year;
                        DateTime dt = new DateTime(yr, mo, d);
                        if (dt > now.AddDays(3)) dt = dt.AddYears(-1);
                        return dt.Date;
                    }
                }
            }
            catch { }
            return DateTime.MinValue;
        }

        internal static string FormatReleaseDate(string raw)
        {
            DateTime dt = ParseLzTime(raw);
            if (dt == DateTime.MinValue) return "";
            return dt.ToString("yyyy/MM/dd");
        }
    }

    internal static class PanShareCloud
    {
        private const string IlanzouBase = "https://apiw.ilanzou.com";
        private const string FeijipanBase = "https://api.feijipan.com";
        private const string IlanzouKey = "lanZouY-disk-app";
        private const string FeijipanKey = "dingHao-disk-app";
        private const string SharedUuid = "ashby-web-client-0001";

        internal static string ProviderOf(string shareUrl)
        {
            try
            {
                string host = new Uri(shareUrl).Host.ToLowerInvariant();
                if (host == "ilanzou.com" || host.EndsWith(".ilanzou.com")) return "ilanzou";
                if (host == "feijipan.com" || host.EndsWith(".feijipan.com")) return "feijipan";
            }
            catch { }
            return "lanzou";
        }

        private static string ApiRoot(string provider)
        {
            return provider == "feijipan" ? FeijipanBase + "/ws" : IlanzouBase + "/unproved";
        }

        private static string KeyOf(string provider)
        {
            return provider == "feijipan" ? FeijipanKey : IlanzouKey;
        }

        private static string EncryptHex(string plain, string key)
        {
            using (Aes aes = Aes.Create())
            {
                aes.Mode = CipherMode.ECB;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = Encoding.UTF8.GetBytes(key);
                byte[] data = Encoding.UTF8.GetBytes(plain ?? "");
                using (ICryptoTransform enc = aes.CreateEncryptor())
                {
                    byte[] output = enc.TransformFinalBlock(data, 0, data.Length);
                    StringBuilder sb = new StringBuilder(output.Length * 2);
                    for (int i = 0; i < output.Length; i++) sb.Append(output[i].ToString("X2"));
                    return sb.ToString();
                }
            }
        }

        private static string SignedQuery(string provider)
        {
            long ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return "devType=6&devModel=Chrome&uuid=" + Uri.EscapeDataString(SharedUuid)
                + "&extra=2&timestamp=" + EncryptHex(ms.ToString(), KeyOf(provider));
        }

        private static string ExtractShareId(string shareUrl)
        {
            Match m = Regex.Match(shareUrl ?? "", @"/s/([A-Za-z0-9_-]+)");
            if (m.Success) return m.Groups[1].Value;
            throw new Exception("\u5206\u4eab\u94fe\u63a5\u683c\u5f0f\u65e0\u6548");
        }

        private static string ExtractCode(string shareUrl, string pwd)
        {
            try
            {
                Match m = Regex.Match(shareUrl ?? "", @"[?&]code=([^&#]+)");
                if (m.Success) return Uri.UnescapeDataString(m.Groups[1].Value);
            }
            catch { }
            return (pwd ?? "").Trim();
        }

        private static string HttpGetText(string url, string referer, int timeoutMs)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = LanzouCloud.UserAgent;
            req.Accept = "application/json, text/plain, */*";
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            if (!string.IsNullOrEmpty(referer)) { try { req.Referer = referer; } catch { } }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static string HttpPostEmpty(string url, string referer, int timeoutMs)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.UserAgent = LanzouCloud.UserAgent;
            req.Accept = "application/json, text/plain, */*";
            req.ContentType = "application/json;charset=UTF-8";
            req.ContentLength = 0;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            if (!string.IsNullOrEmpty(referer)) { try { req.Referer = referer; } catch { } }
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static Dictionary<string, object> ParseJson(string txt, string failMessage)
        {
            Dictionary<string, object> d = null;
            try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(txt ?? ""); } catch { }
            if (d == null) throw new Exception(failMessage);
            int code;
            if (d.ContainsKey("code") && int.TryParse(Convert.ToString(d["code"]), out code) && code != 200)
            {
                string msg = d.ContainsKey("msg") ? Convert.ToString(d["msg"]) : "";
                throw new Exception(string.IsNullOrEmpty(msg) ? failMessage : msg);
            }
            return d;
        }

        private static Dictionary<string, object> RequestJson(string url, bool post, string referer)
        {
            string txt;
            try
            {
                txt = post ? HttpPostEmpty(url, referer, 20000) : HttpGetText(url, referer, 20000);
            }
            catch (WebException ex)
            {
                HttpWebResponse resp = ex.Response as HttpWebResponse;
                if (resp != null)
                {
                    try
                    {
                        using (Stream s = resp.GetResponseStream())
                        using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                        {
                            string body = sr.ReadToEnd();
                            if (!string.IsNullOrEmpty(body)) ParseJson(body, "\u63a5\u53e3\u8bf7\u6c42\u5931\u8d25");
                        }
                    }
                    catch (Exception inner) { if (inner is WebException || inner is IOException) { } else throw; }
                    throw new Exception("\u63a5\u53e3\u8bf7\u6c42\u5931\u8d25\uff08\u670d\u52a1\u5668\u8fd4\u56de " + (int)resp.StatusCode + "\uff09");
                }
                if (ex.Status == WebExceptionStatus.Timeout) throw new Exception("\u63a5\u53e3\u8bf7\u6c42\u8d85\u65f6");
                throw new Exception("\u65e0\u6cd5\u8fde\u63a5\u5206\u4eab\u63a5\u53e3");
            }
            return ParseJson(txt, "\u63a5\u53e3\u8fd4\u56de\u5f02\u5e38");
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return "";
            object v = d[key];
            if (v == null) return "";
            return Convert.ToString(v).Trim();
        }

        private static bool IsFolder(Dictionary<string, object> it)
        {
            string ft = Str(it, "fileType");
            int n;
            if (int.TryParse(ft, out n) && n == 2) return true;
            string fid = Str(it, "fileId");
            string folderId = Str(it, "folderId");
            return fid.Length == 0 && folderId.Length > 0;
        }

        private static void AddFile(List<CloudFile> result, Dictionary<string, object> it)
        {
            string id = Str(it, "fileId");
            if (id.Length == 0) return;
            CloudFile f = new CloudFile();
            f.Id = id;
            f.Name = WebUtility.HtmlDecode(Str(it, "fileName"));
            if (f.Name.Length == 0) f.Name = WebUtility.HtmlDecode(Str(it, "name"));
            f.Time = Str(it, "updTime");
            if (f.Time.Length == 0) f.Time = Str(it, "addTime");
            f.Size = Str(it, "fileSize");
            if (f.Size.Length == 0) f.Size = Str(it, "size");
            f.UserId = Str(it, "userId");
            result.Add(f);
        }

        private static void CollectFolder(string provider, string root, string shareId, string shareUrl, string folderId, List<CloudFile> result, int depth)
        {
            if (depth > 3 || string.IsNullOrEmpty(folderId)) return;
            int offset = 1;
            for (int page = 0; page < 10; page++)
            {
                string url = root + "/share/list?" + SignedQuery(provider)
                    + "&shareId=" + Uri.EscapeDataString(shareId)
                    + "&folderId=" + Uri.EscapeDataString(folderId)
                    + "&offset=" + offset + "&limit=100";
                Dictionary<string, object> data = RequestJson(url, false, shareUrl);
                IList items = data.ContainsKey("list") ? data["list"] as IList : null;
                if (items == null || items.Count == 0) break;
                for (int i = 0; i < items.Count; i++)
                {
                    Dictionary<string, object> it = items[i] as Dictionary<string, object>;
                    if (it == null) continue;
                    if (IsFolder(it))
                    {
                        string sub = Str(it, "folderId");
                        if (sub.Length > 0 && sub != folderId) CollectFolder(provider, root, shareId, shareUrl, sub, result, depth + 1);
                    }
                    else AddFile(result, it);
                }
                int total = 0;
                if (data.ContainsKey("total")) { try { total = Convert.ToInt32(data["total"]); } catch { total = 0; } }
                if (items.Count < 100 || (total > 0 && offset * 100 >= total)) break;
                offset++;
            }
        }

        internal static List<CloudFile> ListFiles(string provider, string shareUrl, string pwd)
        {
            string shareId = ExtractShareId(shareUrl);
            string code = ExtractCode(shareUrl, pwd);
            string root = ApiRoot(provider);
            string url = root + "/recommend/list?" + SignedQuery(provider)
                + "&code=" + Uri.EscapeDataString(code)
                + "&shareId=" + Uri.EscapeDataString(shareId)
                + "&type=0&offset=1&limit=100";
            Dictionary<string, object> data = RequestJson(url, false, shareUrl);
            IList list = data.ContainsKey("list") ? data["list"] as IList : null;
            if (list == null || list.Count == 0) throw new Exception("\u5206\u4eab\u94fe\u63a5\u65e0\u6548\u6216\u5df2\u5931\u6548");
            Dictionary<string, object> share = list[0] as Dictionary<string, object>;
            if (share == null) throw new Exception("\u5206\u4eab\u6570\u636e\u89e3\u6790\u5931\u8d25");
            List<CloudFile> result = new List<CloudFile>();
            IList rootItems = share.ContainsKey("fileList") ? share["fileList"] as IList : null;
            if (rootItems == null) return result;
            for (int i = 0; i < rootItems.Count; i++)
            {
                Dictionary<string, object> it = rootItems[i] as Dictionary<string, object>;
                if (it == null) continue;
                if (IsFolder(it))
                {
                    string folderId = Str(it, "folderId");
                    if (folderId.Length > 0) CollectFolder(provider, root, shareId, shareUrl, folderId, result, 0);
                }
                else AddFile(result, it);
            }
            return result;
        }

        private static string SafeFileName(string name, string fallbackExt)
        {
            string n = Path.GetFileName((name ?? "").Trim());
            if (string.IsNullOrEmpty(n)) n = "download" + (fallbackExt ?? "");
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n;
        }

        internal static byte[] DownloadSmallFile(string provider, string shareUrl, string pwd, string fileId, string fileName, int maxBytes)
        {
            string dir = Path.Combine(Path.GetTempPath(), "ARKSA-PanSmall", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string save = DownloadFile(provider, shareUrl, pwd, fileId, fileName, null, 1, dir);
                FileInfo fi = new FileInfo(save);
                if (fi.Length > maxBytes) throw new Exception("\u6587\u4ef6\u8d85\u8fc7\u5927\u5c0f\u9650\u5236");
                return File.ReadAllBytes(save);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        internal static string DownloadFile(string provider, string shareUrl, string pwd, string fileId, string fileName, Action<int> onProgress, int minBytes, string customDir, string userId = null)
        {
            string shareId = ExtractShareId(shareUrl);
            string root = ApiRoot(provider);
            string key = KeyOf(provider);
            if (provider == "ilanzou" && string.IsNullOrEmpty(userId))
            {
                try
                {
                    List<CloudFile> listed = ListFiles(provider, shareUrl, pwd);
                    for (int i = 0; i < listed.Count; i++)
                    {
                        if (listed[i] != null && string.Equals(listed[i].Id, fileId, StringComparison.Ordinal)) { userId = listed[i].UserId; break; }
                    }
                }
                catch { }
            }
            long ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string msText = ms.ToString();
            string downloadPlain = provider == "ilanzou" ? (fileId + "|" + (userId ?? "")) : (fileId + "|");
            string downloadUrl = root + "/file/redirect?downloadId=" + EncryptHex(downloadPlain, key)
                + "&enable=1&devType=6&uuid=" + Uri.EscapeDataString(SharedUuid)
                + "&timestamp=" + EncryptHex(msText, key)
                + "&auth=" + EncryptHex(fileId + "|" + msText, key)
                + "&shareId=" + Uri.EscapeDataString(shareId);

            string updDir = string.IsNullOrEmpty(customDir) ? Path.Combine(Path.GetTempPath(), "ARKSA-Update") : customDir;
            Directory.CreateDirectory(updDir);
            string ext = Path.GetExtension(fileName ?? "");
            string save = string.IsNullOrEmpty(customDir)
                ? Path.Combine(updDir, "download" + (ext.Length > 0 ? ext : ".bin"))
                : Path.Combine(updDir, SafeFileName(fileName, ext.Length > 0 ? ext : ".bin"));
            if (File.Exists(save)) { try { File.Delete(save); } catch { } }
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(downloadUrl);
                req.Method = "GET";
                req.UserAgent = LanzouCloud.UserAgent;
                req.Accept = "*/*";
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;
                req.AllowAutoRedirect = true;
                string referer = shareUrl ?? "";
                if (provider == "feijipan") { int q = referer.IndexOf('?'); if (q > 0) referer = referer.Substring(0, q); }
                try { req.Referer = referer; } catch { }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (FileStream fs = new FileStream(save, FileMode.Create, FileAccess.Write))
                    LanzouCloud.CopyStreamWithProgress(s, fs, resp.ContentLength, onProgress);
            }
            catch (WebException ex)
            {
                try { if (File.Exists(save)) File.Delete(save); } catch { }
                if (ex.Status == WebExceptionStatus.Timeout) throw new Exception("\u4e0b\u8f7d\u8d85\u65f6");
                throw new Exception("\u4e0b\u8f7d\u5931\u8d25\uff1a" + ex.Message);
            }
            catch (Exception ex)
            {
                try { if (File.Exists(save)) File.Delete(save); } catch { }
                throw new Exception("\u4e0b\u8f7d\u5931\u8d25\uff1a" + ex.Message);
            }
            if (!File.Exists(save) || new FileInfo(save).Length < minBytes) throw new Exception("\u4e0b\u8f7d\u5230\u7684\u6587\u4ef6\u65e0\u6548");
            return save;
        }
    }
}
