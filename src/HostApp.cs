using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Ashby")]
[assembly: AssemblyDescription("Ashby")]
[assembly: AssemblyProduct("Ashby")]
[assembly: AssemblyFileVersion("1.0.3.0")]
[assembly: AssemblyVersion("1.0.3.0")]

namespace AshbyApp
{
    internal static class Program
    {
        internal const string AppVersion = "V1.0.3";
        internal static volatile string UiLanguage = "zh";
        internal static string T(string zh, string en) { return UiLanguage == "en" ? en : zh; }
        internal const string GitHubRepositoryUrl = "https://github.com/ASH-Prime/ashby";
        internal const string GitHubRawManifestUrl = "https://raw.githubusercontent.com/ASH-Prime/ashby/main/update.json";
        internal const string GitHubReleasesApiUrl = "https://api.github.com/repos/ASH-Prime/ashby/releases/latest";
        internal static readonly string[] GitHubMirrorPrefixes = new string[]
        {
            "https://gh-proxy.com/",
            "https://gh-proxy.org/"
        };

        private static byte[] HttpGetBytes(string url, int timeoutMs, int maxBytes)
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls; } catch { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "Ashby-Updater";
            req.Accept = "application/vnd.github+json, application/json, */*";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.AllowAutoRedirect = true;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[16384];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + n > maxBytes) throw new Exception("\u54cd\u5e94\u5185\u5bb9\u8d85\u8fc7\u5927\u5c0f\u9650\u5236");
                    ms.Write(buf, 0, n);
                }
                return ms.ToArray();
            }
        }

        private static Version ParseNumericVersion(string text)
        {
            Match m = Regex.Match(text ?? "", @"(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return null;
            int major = int.Parse(m.Groups[1].Value);
            int minor = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
            int build = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
            int revision = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
            return new Version(major, minor, build, revision);
        }

        private static string FormatDisplayVersion(Version v)
        {
            if (v == null) return AppVersion;
            return "V" + v.Major + "." + v.Minor + "." + v.Build;
        }

        private static Dictionary<string, object> BuildUpdateInfo(Dictionary<string, object> rel, Version current)
        {
            if (rel == null) return null;
            string tag = rel.ContainsKey("version") && rel["version"] != null ? Convert.ToString(rel["version"]) : "";
            if (tag.Length == 0 && rel.ContainsKey("tag_name") && rel["tag_name"] != null) tag = Convert.ToString(rel["tag_name"]);
            if (tag.Length == 0 && rel.ContainsKey("name") && rel["name"] != null) tag = Convert.ToString(rel["name"]);
            Version latest = ParseNumericVersion(tag);
            if (latest == null) return null;
            string notes = "";
            if (rel.ContainsKey("notes") && rel["notes"] != null) notes = Convert.ToString(rel["notes"]).Trim();
            else if (rel.ContainsKey("body") && rel["body"] != null) notes = Convert.ToString(rel["body"]).Trim();
            string pageUrl = rel.ContainsKey("page") && rel["page"] != null ? Convert.ToString(rel["page"]) : "";
            if (pageUrl.Length == 0 && rel.ContainsKey("html_url") && rel["html_url"] != null) pageUrl = Convert.ToString(rel["html_url"]);
            if (pageUrl.Length == 0) pageUrl = GitHubRepositoryUrl + "/releases/latest";
            string downloadUrl = rel.ContainsKey("download") && rel["download"] != null ? Convert.ToString(rel["download"]).Trim() : "";
            if (downloadUrl.Length == 0 && rel.ContainsKey("downloadUrl") && rel["downloadUrl"] != null) downloadUrl = Convert.ToString(rel["downloadUrl"]).Trim();
            if (downloadUrl.Length == 0 && rel.ContainsKey("browser_download_url") && rel["browser_download_url"] != null) downloadUrl = Convert.ToString(rel["browser_download_url"]).Trim();
            string assetName = rel.ContainsKey("assetName") && rel["assetName"] != null ? Convert.ToString(rel["assetName"]).Trim() : "";
            if (downloadUrl.Length == 0 && rel.ContainsKey("assets") && rel["assets"] is IList)
            {
                IList assets = (IList)rel["assets"];
                for (int k = 0; k < assets.Count; k++)
                {
                    Dictionary<string, object> a = assets[k] as Dictionary<string, object>;
                    if (a == null) continue;
                    string nm = a.ContainsKey("name") && a["name"] != null ? Convert.ToString(a["name"]) : "";
                    string dl = a.ContainsKey("browser_download_url") && a["browser_download_url"] != null ? Convert.ToString(a["browser_download_url"]) : "";
                    if (dl.Length == 0) continue;
                    if (nm.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && (assetName.Length == 0 || nm.Equals("Ashby.exe", StringComparison.OrdinalIgnoreCase)))
                    {
                        assetName = nm;
                        downloadUrl = dl;
                    }
                }
            }
            if (downloadUrl.StartsWith("/", StringComparison.Ordinal)) downloadUrl = GitHubRepositoryUrl + downloadUrl;
            bool hasUpdate = latest > current;
            Dictionary<string, object> info = new Dictionary<string, object>();
            info["current"] = FormatDisplayVersion(current);
            info["latest"] = FormatDisplayVersion(latest);
            info["hasUpdate"] = hasUpdate;
            info["message"] = notes.Length > 0 ? notes : (hasUpdate ? "\u53d1\u73b0\u65b0\u7248\u672c\uff0c\u8bf7\u7acb\u5373\u66f4\u65b0" : "\u5f53\u524d\u5df2\u662f\u6700\u65b0\u7248\u672c");
            info["downloadUrl"] = downloadUrl;
            info["assetName"] = assetName;
            info["pageUrl"] = pageUrl;
            return info;
        }

        internal static Dictionary<string, object> CheckForUpdates()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Version current = ParseNumericVersion(AppVersion) ?? new Version(1, 0, 0, 0);
            List<string> urls = new List<string>();
            for (int i = 0; i < GitHubMirrorPrefixes.Length; i++) urls.Add(GitHubMirrorPrefixes[i] + GitHubRawManifestUrl);
            urls.Add(GitHubRawManifestUrl);
            string lastError = "";
            bool sawNotFound = false;
            for (int i = 0; i < urls.Count; i++)
            {
                try
                {
                    byte[] raw = HttpGetBytes(urls[i], 9000, 512 * 1024);
                    string text = Encoding.UTF8.GetString(raw).Trim();
                    if (text.StartsWith("<", StringComparison.Ordinal)) throw new Exception("\u8fd4\u56de\u5185\u5bb9\u4e0d\u662f\u6709\u6548\u7684\u66f4\u65b0\u6e05\u5355");
                    Dictionary<string, object> rel = ser.Deserialize<Dictionary<string, object>>(text);
                    Dictionary<string, object> info = BuildUpdateInfo(rel, current);
                    if (info != null) return info;
                    throw new Exception("\u66f4\u65b0\u6e05\u5355\u683c\u5f0f\u65e0\u6548");
                }
                catch (WebException wex)
                {
                    HttpWebResponse wr = wex.Response as HttpWebResponse;
                    if (wr != null && (wr.StatusCode == HttpStatusCode.NotFound || wr.StatusCode == HttpStatusCode.Forbidden)) sawNotFound = true;
                    lastError = wex.Message;
                }
                catch (Exception ex) { lastError = ex.Message; }
            }
            try
            {
                byte[] raw = HttpGetBytes(GitHubReleasesApiUrl, 9000, 512 * 1024);
                Dictionary<string, object> rel = ser.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(raw).Trim());
                Dictionary<string, object> info = BuildUpdateInfo(rel, current);
                if (info != null) return info;
            }
            catch (WebException wex)
            {
                HttpWebResponse wr = wex.Response as HttpWebResponse;
                if (wr != null && (wr.StatusCode == HttpStatusCode.NotFound || wr.StatusCode == HttpStatusCode.Forbidden)) sawNotFound = true;
                lastError = wex.Message;
            }
            catch (Exception ex) { lastError = ex.Message; }
            if (sawNotFound)
            {
                Dictionary<string, object> none = new Dictionary<string, object>();
                none["current"] = FormatDisplayVersion(current);
                none["latest"] = FormatDisplayVersion(current);
                none["hasUpdate"] = false;
                none["message"] = "GitHub \u4ed3\u5e93\u6682\u672a\u53d1\u5e03\u53ef\u7528\u7248\u672c";
                none["downloadUrl"] = "";
                none["assetName"] = "";
                none["pageUrl"] = GitHubRepositoryUrl + "/releases";
                return none;
            }
            throw new Exception("\u68c0\u67e5\u66f4\u65b0\u5931\u8d25\uff1a" + (lastError.Length > 0 ? lastError : "\u65e0\u6cd5\u8fde\u63a5 GitHub"));
        }

        internal static Dictionary<string, object> DownloadAndPrepareUpdate(string url)
        {
            if (string.IsNullOrEmpty(url)) throw new Exception("\u6ca1\u6709\u53ef\u7528\u7684\u66f4\u65b0\u4e0b\u8f7d\u5730\u5740");
            Uri checkUri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out checkUri) || !string.Equals(checkUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                throw new Exception("\u66f4\u65b0\u4e0b\u8f7d\u5730\u5740\u65e0\u6548");
            List<string> candidates = new List<string>();
            bool isGitHub = url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://raw.githubusercontent.com/", StringComparison.OrdinalIgnoreCase);
            if (isGitHub)
            {
                for (int i = 0; i < GitHubMirrorPrefixes.Length; i++) candidates.Add(GitHubMirrorPrefixes[i] + url);
            }
            candidates.Add(url);
            string tempFile = Path.Combine(Path.GetTempPath(), "Ashby_update_" + Guid.NewGuid().ToString("N") + ".exe");
            string lastError = "";
            bool downloaded = false;
            for (int i = 0; i < candidates.Count; i++)
            {
                try
                {
                    byte[] raw = HttpGetBytes(candidates[i], 30000, 200 * 1024 * 1024);
                    if (raw == null || raw.Length < 64 * 1024) throw new Exception("\u66f4\u65b0\u6587\u4ef6\u5927\u5c0f\u5f02\u5e38");
                    File.WriteAllBytes(tempFile, raw);
                    downloaded = true;
                    break;
                }
                catch (Exception ex) { lastError = ex.Message; }
            }
            if (!downloaded) throw new Exception("\u66f4\u65b0\u6587\u4ef6\u4e0b\u8f7d\u5931\u8d25\uff1a" + lastError);
            string exePath = Application.ExecutablePath;
            string cmdPath = Path.Combine(Path.GetTempPath(), "Ashby_update_" + Guid.NewGuid().ToString("N") + ".cmd");
            string script =
                "@echo off\r\n" +
                "ping -n 2 127.0.0.1 >nul\r\n" +
                ":retry\r\n" +
                "copy /Y \"" + tempFile + "\" \"" + exePath + "\" >nul 2>nul\r\n" +
                "if not errorlevel 1 goto done\r\n" +
                "ping -n 2 127.0.0.1 >nul\r\n" +
                "goto retry\r\n" +
                ":done\r\n" +
                "start \"\" \"" + exePath + "\"\r\n" +
                "del \"%~f0\" >nul 2>nul\r\n";
            File.WriteAllText(cmdPath, script, Encoding.Default);
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c \"" + cmdPath + "\"");
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(psi);
            Dictionary<string, object> res = new Dictionary<string, object>();
            res["ready"] = true;
            res["size"] = new FileInfo(tempFile).Length;
            return res;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length >= 3 && string.Equals(args[0], "--cleanup-wait", StringComparison.OrdinalIgnoreCase))
            {
                RunCleanupWatch(args[1], args[2]);
                return;
            }
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args != null && args.Length >= 2 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    string outFile = args[1];
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> st = CfAccountManager.Snapshot();
                    File.WriteAllText(outFile, ser.Serialize(st), Encoding.UTF8);
                    Environment.ExitCode = 0;
                }
                catch (Exception ex)
                {
                    try { File.WriteAllText(args[1], "ERR:" + ex.Message, Encoding.UTF8); } catch { }
                    Environment.ExitCode = 1;
                }
                return;
            }
            try { Application.Run(new MainForm()); }
            catch (Exception ex)
            {
                try { AppLog.Error(ex.ToString()); } catch { }
                MessageBox.Show(Program.T("\u7a0b\u5e8f\u53d1\u751f\u9519\u8bef\uff1a", "Application error: ") + ex.Message, "Ashby", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void RunCleanupWatch(string pidText, string win64)
        {
            int pid = 0;
            if (!int.TryParse(pidText, out pid) || pid <= 0 || string.IsNullOrEmpty(win64)) return;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (!p.HasExited) p.WaitForExit();
                }
            }
            catch { }
            Thread.Sleep(300);
            string[] names = new string[] { "cf-proxy-status.json", "cf-account-switch.json", "cf-account-switch.log", "cf_account_switch.dll" };
            for (int attempt = 0; attempt < 16; attempt++)
            {
                bool gameRunning = false;
                try
                {
                    Process[] ps = Process.GetProcessesByName("ArkAscended");
                    gameRunning = ps.Length > 0;
                    for (int i = 0; i < ps.Length; i++) { try { ps[i].Dispose(); } catch { } }
                }
                catch { }
                if (gameRunning) return;
                bool left = false;
                foreach (string name in names)
                {
                    string path = Path.Combine(win64, name);
                    try
                    {
                        if (File.Exists(path)) File.Delete(path);
                        if (File.Exists(path)) left = true;
                    }
                    catch { left = true; }
                }
                if (!left) return;
                Thread.Sleep(250);
            }
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            string simpleName = new AssemblyName(args.Name).Name + ".dll";
            if (simpleName.Equals("Microsoft.Web.WebView2.Core.dll", StringComparison.OrdinalIgnoreCase) ||
                simpleName.Equals("Microsoft.Web.WebView2.WinForms.dll", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    byte[] data = ReadResourceBytes(simpleName);
                    if (data != null && data.Length > 0) return Assembly.Load(data);
                }
                catch { }
            }
            return null;
        }

        internal static byte[] ReadResourceBytes(string name)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch { return null; }
        }

        internal static string ReadResourceText(string name)
        {
            byte[] data = ReadResourceBytes(name);
            if (data == null) return "";
            int off = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF ? 3 : 0;
            return Encoding.UTF8.GetString(data, off, data.Length - off);
        }

        internal static string EnsureLoaderDll()
        {
            string dir = AppPaths.LoaderDir;
            string path = Path.Combine(dir, "WebView2Loader.dll");
            byte[] data = ReadResourceBytes("WebView2Loader.dll");
            if (data == null || data.Length == 0) throw new Exception("\u7a0b\u5e8f\u5185\u5d4c\u7684 WebView2Loader.dll \u7f3a\u5931");
            bool write = true;
            try
            {
                if (File.Exists(path) && new FileInfo(path).Length == data.Length) write = false;
            }
            catch { }
            if (write)
            {
                string tmp = path + ".tmp";
                File.WriteAllBytes(tmp, data);
                File.Copy(tmp, path, true);
                try { File.Delete(tmp); } catch { }
            }
            return dir;
        }
    }

    internal sealed class MainForm : Form
    {
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;
        private const int HTCLIENT = 1;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;
        private const int RESIZE_BORDER = 6;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int attributeValue, int attributeSize);

        private readonly WebView2 webView;
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        private bool initialized;
        private bool webLowPower;
        private FormWindowState lastWindowState;
        private bool allowCloseForUpdate;
#if !ASHBY_DLL_PROXY
        private bool allowCloseOnSession;
        private bool hiddenToTray;
        private NotifyIcon trayIcon;
        private System.Windows.Forms.Timer trayWatchTimer;
#endif

        private static string ConfigFile { get { return Path.Combine(Path.Combine(AppPaths.DataDir, "cf_accounts"), "standalone_config.json"); } }

        public MainForm()
        {
            Text = "Ashby";
            ShowIcon = true;
            ShowInTaskbar = true;
            try
            {
                using (Stream icoStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                {
                    if (icoStream != null) Icon = new Icon(icoStream);
                }
                if (Icon == null)
                {
                    Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                    if (exeIcon != null) Icon = exeIcon;
                }
            }
            catch { }
            ClientSize = new Size(1220, 800);
            MinimumSize = new Size(960, 680);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(RESIZE_BORDER);
            BackColor = Color.FromArgb(250, 250, 250);
            SetStyle(ControlStyles.ResizeRedraw, true);
            webView = new WebView2();
            webView.Dock = DockStyle.Fill;
            webView.DefaultBackgroundColor = Color.FromArgb(250, 250, 250);
            Controls.Add(webView);
            lastWindowState = WindowState;
            Resize += delegate
            {
                if (lastWindowState != WindowState)
                {
                    lastWindowState = WindowState;
                    SyncWindowChrome();
                }
                UpdateWebPower();
            };
            VisibleChanged += delegate { UpdateWebPower(); };
            Shown += async delegate { await InitWebViewAsync(); };
#if !ASHBY_DLL_PROXY
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (allowCloseForUpdate || allowCloseOnSession) return;
                if (e.CloseReason == CloseReason.WindowsShutDown) return;
                if (CfAccountManager.IsSharedSessionActive())
                {
                    e.Cancel = true;
                    HideToTray();
                }
            };
            FormClosed += delegate
            {
                try { if (trayWatchTimer != null) { trayWatchTimer.Stop(); trayWatchTimer.Dispose(); trayWatchTimer = null; } } catch { }
                try { if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); trayIcon = null; } } catch { }
            };
#endif
        }

#if !ASHBY_DLL_PROXY
        private void EnsureTrayIcon()
        {
            if (trayIcon != null) return;
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem openItem = new ToolStripMenuItem(Program.T("\u6253\u5f00 Ashby", "Open Ashby"));
            openItem.Click += delegate { RestoreFromTray(); };
            ToolStripMenuItem exitItem = new ToolStripMenuItem(Program.T("\u9000\u51fa Ashby", "Exit Ashby"));
            exitItem.Click += delegate { ExitFromTray(); };
            menu.Items.Add(openItem);
            menu.Items.Add(exitItem);
            trayIcon = new NotifyIcon();
            trayIcon.Icon = Icon != null ? Icon : SystemIcons.Application;
            trayIcon.Text = "Ashby";
            trayIcon.ContextMenuStrip = menu;
            trayIcon.DoubleClick += delegate { RestoreFromTray(); };
            trayIcon.Visible = false;
        }

        private void HideToTray()
        {
            EnsureTrayIcon();
            hiddenToTray = true;
            ShowInTaskbar = false;
            Hide();
            trayIcon.Visible = true;
            try
            {
                trayIcon.ShowBalloonTip(2500, "Ashby", Program.T("\u5df2\u5728\u540e\u53f0\u8fd0\u884c\uff0c\u672c\u5730\u8ba4\u8bc1\u8f6c\u53d1\u4fdd\u6301\u5de5\u4f5c\u3002\u53cc\u51fb\u6258\u76d8\u56fe\u6807\u53ef\u91cd\u65b0\u6253\u5f00\u3002", "Ashby is running in the background. Local auth forwarding stays active. Double-click the tray icon to reopen."), ToolTipIcon.Info);
            }
            catch { }
            EnsureTrayWatchTimer();
        }

        private void EnsureTrayWatchTimer()
        {
            if (trayWatchTimer == null)
            {
                trayWatchTimer = new System.Windows.Forms.Timer();
                trayWatchTimer.Interval = 1500;
                trayWatchTimer.Tick += delegate
                {
                    if (!hiddenToTray) return;
                    if (!CfAccountManager.IsSharedSessionActive())
                    {
                        trayWatchTimer.Stop();
                        RestoreFromTray();
                    }
                };
            }
            trayWatchTimer.Start();
        }

        private void RestoreFromTray()
        {
            hiddenToTray = false;
            if (trayWatchTimer != null) trayWatchTimer.Stop();
            if (trayIcon != null) trayIcon.Visible = false;
            ShowInTaskbar = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ExitFromTray()
        {
            if (CfAccountManager.IsSharedSessionActive())
            {
                DialogResult closeResult = MessageBox.Show(Program.T("\u5f53\u524d\u4f1a\u8bdd\u8ba4\u8bc1\u8f6c\u53d1\u6b63\u5728\u8fd0\u884c\uff0c\u5173\u95ed\u672c\u7a0b\u5e8f\u4f1a\u4e2d\u65ad\u76f8\u5173\u670d\u52a1\u3002\n\u4ecd\u8981\u5173\u95ed\u5417\uff1f", "Local auth forwarding is currently running. Closing Ashby will interrupt the related service.\nClose anyway?"), "Ashby", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
                if (closeResult != DialogResult.OK) return;
            }
            allowCloseOnSession = true;
            Close();
        }
#endif

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                try { cp.ClassStyle |= 0x20000; } catch { }
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 2;
                DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
            }
            catch { }
        }

        private bool IsMaximized { get { return WindowState == FormWindowState.Maximized; } }

        private Dictionary<string, object> WindowStatePayload()
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["maximized"] = IsMaximized;
            return p;
        }

        private void SyncWindowChrome()
        {
            try
            {
                Padding = IsMaximized ? Padding.Empty : new Padding(RESIZE_BORDER);
                if (WindowState == FormWindowState.Minimized) return;
                if (!initialized || webView == null || webView.CoreWebView2 == null) return;
                Dictionary<string, object> m = new Dictionary<string, object>();
                m["event"] = "window.state";
                m["maximized"] = IsMaximized;
                webView.CoreWebView2.PostWebMessageAsJson(serializer.Serialize(m));
            }
            catch { }
        }

        private void ToggleMaximize()
        {
            if (IsMaximized)
            {
                WindowState = FormWindowState.Normal;
            }
            else
            {
                try { MaximizedBounds = Screen.FromHandle(Handle).WorkingArea; } catch { }
                WindowState = FormWindowState.Maximized;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref m);
                if (m.Result.ToInt32() == HTCLIENT)
                {
                    try
                    {
                        long lp = m.LParam.ToInt64();
                        int sx = (short)(lp & 0xFFFF);
                        int sy = (short)((lp >> 16) & 0xFFFF);
                        Point pt = PointToClient(new Point(sx, sy));
                        bool left = pt.X < RESIZE_BORDER;
                        bool right = pt.X > ClientSize.Width - RESIZE_BORDER;
                        bool top = pt.Y < RESIZE_BORDER;
                        bool bottom = pt.Y > ClientSize.Height - RESIZE_BORDER;
                        if (top && left) m.Result = (IntPtr)HTTOPLEFT;
                        else if (top && right) m.Result = (IntPtr)HTTOPRIGHT;
                        else if (bottom && left) m.Result = (IntPtr)HTBOTTOMLEFT;
                        else if (bottom && right) m.Result = (IntPtr)HTBOTTOMRIGHT;
                        else if (left) m.Result = (IntPtr)HTLEFT;
                        else if (right) m.Result = (IntPtr)HTRIGHT;
                        else if (top) m.Result = (IntPtr)HTTOP;
                        else if (bottom) m.Result = (IntPtr)HTBOTTOM;
                    }
                    catch { }
                }
                return;
            }
            base.WndProc(ref m);
        }

        [DllImport("psapi.dll")] private static extern bool EmptyWorkingSet(IntPtr hProcess);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        private static void TrimProcessMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                EmptyWorkingSet(GetCurrentProcess());
            }
            catch { }
        }
        private void UpdateWebPower()
        {
            try
            {
                if (webView == null || webView.CoreWebView2 == null) return;
                CoreWebView2 core = webView.CoreWebView2;
                bool low = WindowState == FormWindowState.Minimized || !Visible;
                if (low == webLowPower) return;
                webLowPower = low;
                if (low)
                {
                    core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
                    try { core.TrySuspendAsync(); } catch { }
                    TrimProcessMemory();
                }
                else
                {
                    try { if (core.IsSuspended) core.Resume(); } catch { }
                    core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
                }
            }
            catch { }
        }

        private async System.Threading.Tasks.Task InitWebViewAsync()
        {
            try
            {
                string loaderDir = Program.EnsureLoaderDll();
                CoreWebView2Environment.SetLoaderDllFolderPath(loaderDir);
                string userDataDir = Path.Combine(AppPaths.DataDir, "WebView2_CFShared");
                Directory.CreateDirectory(userDataDir);
                CoreWebView2EnvironmentOptions envOptions = new CoreWebView2EnvironmentOptions("--disable-features=msWebOOUI,msPdfOOUI,msSmartScreenProtection --renderer-process-limit=1 --disable-background-networking --disable-component-update --disable-sync --disable-default-apps --no-first-run --disable-gpu --disable-software-rasterizer --in-process-gpu --enable-low-end-device-mode --js-flags=\"--lite-mode --max-old-space-size=64\" --single-process");
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userDataDir, envOptions);
                await webView.EnsureCoreWebView2Async(env);
                CoreWebView2 core = webView.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.WebMessageReceived += OnWebMessage;
                core.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
                string html = Program.ReadResourceText("index.html");
                string js = Program.ReadResourceText("app.js");
                string lucide = Program.ReadResourceText("lucide.min.js");
                byte[] logoTex = Program.ReadResourceBytes("ashby_logo.png");
                if (logoTex != null && logoTex.Length > 0) html = html.Replace("__ASHBY_LOGO__", "data:image/png;base64," + Convert.ToBase64String(logoTex));
                html = html.Replace("<script id=\"lucide-script\"></script>", "<script>\n" + lucide + "\n</script>");
                html = html.Replace("<script id=\"app-script\"></script>", "<script>\n" + js + "\n</script>");
                initialized = true;
                UpdateWebPower();
                core.NavigateToString(html);
                html = null;
                TrimProcessMemory();
                AppLog.Info("UI loaded");
            }
            catch (Exception ex)
            {
                AppLog.Error(ex.ToString());
                MessageBox.Show(this, Program.T("\u754c\u9762\u521d\u59cb\u5316\u5931\u8d25\uff1a", "Failed to initialize the interface: ") + ex.Message + Program.T("\n\u8bf7\u786e\u8ba4\u7cfb\u7edf\u5df2\u5b89\u88c5 WebView2 \u8fd0\u884c\u5e93\u3002", "\nPlease make sure the WebView2 Runtime is installed."), "Ashby", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            int id = 0;
            string action = "";
            Dictionary<string, object> payload = null;
            try
            {
                Dictionary<string, object> msg = serializer.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson);
                if (msg == null) return;
                if (msg.ContainsKey("id") && msg["id"] != null) id = Convert.ToInt32(msg["id"]);
                if (msg.ContainsKey("action") && msg["action"] != null) action = Convert.ToString(msg["action"]);
                if (msg.ContainsKey("payload") && msg["payload"] is Dictionary<string, object>) payload = (Dictionary<string, object>)msg["payload"];
            }
            catch { return; }
            try
            {
                HandleAction(id, action, payload);
            }
            catch (Exception ex)
            {
                PostResponse(id, false, null, ex.Message);
            }
        }

        private static string PayloadStr(Dictionary<string, object> p, string key)
        {
            if (p == null || !p.ContainsKey(key) || p[key] == null) return "";
            return Convert.ToString(p[key]);
        }

        private void HandleAction(int id, string action, Dictionary<string, object> payload)
        {
            if (action == "app.state")
            {
                PostResponse(id, true, BuildState(), "");
                return;
            }
            if (action == "disclaimer.accept")
            {
                AcceptDisclaimer();
                Dictionary<string, object> ack = new Dictionary<string, object>();
                ack["disclaimerAccepted"] = true;
                PostResponse(id, true, ack, "");
                return;
            }
            if (action == "app.exit")
            {
                PostResponse(id, true, null, "");
                try { BeginInvoke(new Action(delegate { Close(); })); } catch { }
                return;
            }
            if (action == "lang.set")
            {
                Program.UiLanguage = PayloadStr(payload, "lang") == "en" ? "en" : "zh";
                PostResponse(id, true, null, "");
                return;
            }
            if (action == "app.openUrl")
            {
                string url = PayloadStr(payload, "url");
                if (!url.StartsWith("https://github.com/ASH-Prime/ashby", StringComparison.OrdinalIgnoreCase) &&
                    !url.StartsWith("https://gh-proxy.com/", StringComparison.OrdinalIgnoreCase) &&
                    !url.StartsWith("https://gh-proxy.org/", StringComparison.OrdinalIgnoreCase))
                    throw new BridgeException("\u4e0d\u652f\u6301\u7684\u94fe\u63a5\u5730\u5740");
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                PostResponse(id, true, null, "");
                return;
            }
            if (action == "window.minimize")
            {
                PostResponse(id, true, WindowStatePayload(), "");
                try { BeginInvoke(new Action(delegate { WindowState = FormWindowState.Minimized; })); } catch { }
                return;
            }
            if (action == "window.toggleMaximize")
            {
                ToggleMaximize();
                PostResponse(id, true, WindowStatePayload(), "");
                return;
            }
            if (action == "window.close")
            {
                PostResponse(id, true, null, "");
                try { BeginInvoke(new Action(delegate { Close(); })); } catch { }
                return;
            }
            if (action == "window.drag")
            {
                PostResponse(id, true, WindowStatePayload(), "");
                try
                {
                    ReleaseCapture();
                    SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
                }
                catch { }
                return;
            }
            if (action == "window.theme")
            {
                string bg = PayloadStr(payload, "bg");
                if (!string.IsNullOrEmpty(bg))
                {
                    try
                    {
                        Color c = ColorTranslator.FromHtml(bg);
                        BackColor = c;
                        webView.DefaultBackgroundColor = c;
                    }
                    catch { }
                }
                PostResponse(id, true, null, "");
                return;
            }
            if (action == "cloud.save")
            {
                Dictionary<string, object> snap = CfAccountManager.SaveCloudSources(PayloadStr(payload, "text"));
                PostResponse(id, true, MergeState(snap), "");
                return;
            }
            if (action == "account.select")
            {
                Dictionary<string, object> snap = CfAccountManager.SelectAccount(PayloadStr(payload, "key"));
                PostResponse(id, true, MergeState(snap), "");
                return;
            }
            if (action == "account.removeLocal")
            {
                Dictionary<string, object> snap = CfAccountManager.RemoveLocalAccount(PayloadStr(payload, "key"));
                PostResponse(id, true, MergeState(snap), "");
                return;
            }
            if (action == "account.rename")
            {
                Dictionary<string, object> snap = CfAccountManager.RenameAccount(PayloadStr(payload, "key"), PayloadStr(payload, "name"));
                PostResponse(id, true, MergeState(snap), "");
                return;
            }
            if (action == "account.share")
            {
                string shareKey = PayloadStr(payload, "key");
                RespondInBackground(id, delegate { return CfAccountManager.ShareAccount(shareKey); });
                return;
            }
            if (action == "mods.list")
            {
                string modsKey = PayloadStr(payload, "key");
                RespondInBackground(id, delegate { return CfAccountManager.OwnedMods(modsKey); });
                return;
            }
            if (action == "mods.all")
            {
                RespondInBackground(id, delegate { return CfAccountManager.AllOwnedMods(); });
                return;
            }
            if (action == "live.delete")
            {
                if (CfAccountManager.IsSharedSessionActive() || Process.GetProcessesByName("ArkAscended").Length > 0)
                    throw new BridgeException("\u6e38\u620f\u6b63\u5728\u8fd0\u884c\u4e2d\uff0c\u8bf7\u5148\u9000\u51fa\u6e38\u620f");
                string exe = LoadGameExe();
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
                    throw new BridgeException("\u672a\u627e\u5230\u6e38\u620f\u76ee\u5f55\uff0c\u65e0\u6cd5\u5b9a\u4f4d\u672c\u5730\u767b\u5f55\u4f1a\u8bdd\u6587\u4ef6");
                bool existed = CfAccountManager.DeleteLiveUserInfo(exe);
                Dictionary<string, object> st = BuildState();
                st["liveDeleted"] = existed;
                PostResponse(id, true, st, "");
                return;
            }
            if (action == "update.check")
            {
                RespondInBackground(id, delegate { return global::AshbyApp.Program.CheckForUpdates(); });
                return;
            }
            if (action == "update.download")
            {
                string url = PayloadStr(payload, "url");
                if (string.IsNullOrEmpty(url)) throw new BridgeException("\u6ca1\u6709\u53ef\u7528\u7684\u66f4\u65b0\u4e0b\u8f7d\u5730\u5740");
                RespondInBackground(id, delegate
                {
                    try
                    {
                        Dictionary<string, object> res = global::AshbyApp.Program.DownloadAndPrepareUpdate(url);
                        allowCloseForUpdate = true;
                        return res;
                    }
                    catch
                    {
                        allowCloseForUpdate = false;
                        throw;
                    }
                });
                return;
            }
            if (action == "import.pick")
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = Program.T("\u9009\u62e9\u8d26\u53f7 JSON \u6587\u4ef6\uff08\u53ef\u591a\u9009\uff09", "Select account JSON file(s)");
                    dlg.Filter = Program.T("JSON \u6587\u4ef6 (*.json)|*.json|\u6240\u6709\u6587\u4ef6 (*.*)|*.*", "JSON files (*.json)|*.json|All files (*.*)|*.*");
                    dlg.Multiselect = true;
                    dlg.CheckFileExists = true;
                    if (dlg.ShowDialog(this) != DialogResult.OK)
                    {
                        Dictionary<string, object> cancel = new Dictionary<string, object>();
                        cancel["cancelled"] = true;
                        PostResponse(id, true, cancel, "");
                        return;
                    }
                    Dictionary<string, object> preview = CfAccountManager.PreviewImportFiles(dlg.FileNames);
                    PostResponse(id, true, preview, "");
                }
                return;
            }
            if (action == "import.apply")
            {
                Dictionary<string, object> snap = CfAccountManager.ApplyPendingImport();
                PostResponse(id, true, MergeState(snap), "");
                return;
            }
            if (action == "game.browse")
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = Program.T("\u9009\u62e9\u6e38\u620f\u6839\u76ee\u5f55\uff08ARK Survival Ascended \u6587\u4ef6\u5939\uff09\uff0c\u7a0b\u5e8f\u4f1a\u81ea\u52a8\u5b9a\u4f4d\u6e38\u620f\u7a0b\u5e8f", "Select the game root folder (ARK Survival Ascended folder). The game executable will be located automatically.");
                    dlg.ShowNewFolderButton = false;
                    string currentDir = GameDirFromExe(LoadGameExe());
                    if (!string.IsNullOrEmpty(currentDir) && Directory.Exists(currentDir)) dlg.SelectedPath = currentDir;
                    if (dlg.ShowDialog(this) != DialogResult.OK)
                    {
                        Dictionary<string, object> cancel = new Dictionary<string, object>();
                        cancel["cancelled"] = true;
                        PostResponse(id, true, cancel, "");
                        return;
                    }
                    string selected = ResolveGameExeFromDir(dlg.SelectedPath);
                    if (string.IsNullOrEmpty(selected))
                        throw new BridgeException("\u6240\u9009\u76ee\u5f55\u4e0b\u672a\u627e\u5230\u6e38\u620f\u7a0b\u5e8f\uff0c\u8bf7\u9009\u62e9 ARK Survival Ascended \u6839\u76ee\u5f55");
                    SaveGameExe(selected);
                    PostResponse(id, true, BuildState(), "");
                }
                return;
            }
            if (action == "cloud.refresh")
            {
                RespondInBackground(id, delegate { return MergeState(CfAccountManager.RefreshCloud()); });
                return;
            }
            if (action == "game.launch")
            {
                string exe = LoadGameExe();
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) throw new BridgeException("\u672a\u627e\u5230\u6e38\u620f\u76ee\u5f55\uff0c\u8bf7\u5148\u70b9\u51fb\u300c\u66f4\u6539\u300d\u9009\u62e9\u6e38\u620f\u6839\u76ee\u5f55");
                if (CfAccountManager.IsSharedSessionActive()) throw new BridgeException("\u6e38\u620f\u6b63\u5728\u8fd0\u884c\u4e2d");
                Dictionary<string, object> cur = CfAccountManager.Snapshot();
                string selectedKey = cur.ContainsKey("selectedKey") && cur["selectedKey"] != null ? Convert.ToString(cur["selectedKey"]) : "";
                bool selectedUsable = cur.ContainsKey("selectedUsable") && cur["selectedUsable"] != null && Convert.ToBoolean(cur["selectedUsable"]);
                if (selectedKey.Length == 0)
                    throw new BridgeException("\u8bf7\u5148\u5728\u8d26\u53f7\u5217\u8868\u4e2d\u9009\u62e9\u4e00\u4e2a\u8d26\u53f7");
                if (!selectedUsable)
                    throw new BridgeException("\u6240\u9009\u8d26\u53f7\u7684\u51ed\u636e\u5df2\u8fc7\u671f\uff0c\u8bf7\u91cd\u65b0\u5bfc\u5165/\u5237\u65b0\u4e91\u7aef\uff0c\u6216\u6539\u9009\u5176\u4ed6\u8d26\u53f7");
                bool autoCloseAfterLaunch = false;
#if ASHBY_DLL_PROXY
                autoCloseAfterLaunch = true;
#endif
                RespondInBackground(id, delegate
                {
                    string win64 = Path.GetDirectoryName(exe);
                    InjectResult ir = CfAccountManager.LaunchShared(exe, win64);
                    if (!ir.Ok) throw new BridgeException(ir.Message);
                    return BuildState();
                }, autoCloseAfterLaunch);
                return;
            }
            PostResponse(id, false, null, "\u672a\u77e5\u64cd\u4f5c\uff1a" + action);
        }

        private void RespondInBackground(int id, Func<Dictionary<string, object>> work, bool closeOnSuccess = false)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = true;
                object data = null;
                string error = "";
                try { data = work(); }
                catch (Exception ex)
                {
                    ok = false;
                    error = ex.Message;
                    AppLog.Error(ex.ToString());
                }
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke(new Action(delegate
                    {
                        PostResponse(id, ok, data, error);
                        if (ok && closeOnSuccess)
                        {
                            try { if (!IsDisposed) Close(); } catch { }
                        }
                    }));
                }
                catch { }
            });
        }

        private void PostResponse(int id, bool ok, object data, string error)
        {
            try
            {
                if (!initialized || webView == null || webView.CoreWebView2 == null) return;
                Dictionary<string, object> r = new Dictionary<string, object>();
                r["id"] = id;
                r["ok"] = ok;
                if (ok) r["data"] = data;
                else r["error"] = error ?? "\u64cd\u4f5c\u5931\u8d25";
                webView.CoreWebView2.PostWebMessageAsJson(serializer.Serialize(r));
            }
            catch { }
        }

        private Dictionary<string, object> MergeState(Dictionary<string, object> st)
        {
            if (st == null) st = CfAccountManager.Snapshot();
            string exe = LoadGameExe();
            st["gameExe"] = exe ?? "";
            st["gameDir"] = GameDirFromExe(exe ?? "");
            st["gameExists"] = !string.IsNullOrEmpty(exe) && File.Exists(exe);
            st["sessionActive"] = CfAccountManager.IsSharedSessionActive();
            st["gameRunning"] = Convert.ToBoolean(st["sessionActive"]) || Process.GetProcessesByName("ArkAscended").Length > 0;
            st["version"] = Program.AppVersion;
            st["disclaimerAccepted"] = IsDisclaimerAccepted();
            st["windowMaximized"] = IsMaximized;
            string livePath = CfAccountManager.LiveUserInfoPathForExe(exe ?? "");
            st["liveUserInfoPath"] = livePath;
            st["liveUserInfoExists"] = !string.IsNullOrEmpty(livePath) && File.Exists(livePath);
            return st;
        }

        private Dictionary<string, object> BuildState()
        {
            return MergeState(CfAccountManager.Snapshot());
        }

        private static Dictionary<string, object> LoadConfig()
        {
            try
            {
                if (File.Exists(ConfigFile))
                {
                    Dictionary<string, object> cfg = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(ConfigFile, Encoding.UTF8));
                    if (cfg != null) return cfg;
                }
            }
            catch { }
            return new Dictionary<string, object>();
        }

        private static void SaveConfig(Dictionary<string, object> cfg)
        {
            try
            {
                string dir = Path.GetDirectoryName(ConfigFile);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(ConfigFile, new JavaScriptSerializer().Serialize(cfg ?? new Dictionary<string, object>()), new UTF8Encoding(false));
            }
            catch { }
        }

        private static bool IsDisclaimerAccepted()
        {
            Dictionary<string, object> cfg = LoadConfig();
            object v;
            if (!cfg.TryGetValue("disclaimerAccepted", out v) || v == null) return false;
            try { return Convert.ToBoolean(v); } catch { return false; }
        }

        private static void AcceptDisclaimer()
        {
            Dictionary<string, object> cfg = LoadConfig();
            cfg["disclaimerAccepted"] = true;
            SaveConfig(cfg);
        }

        private static string ResolveGameExeFromDir(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "";
                string[] rels = new string[]
                {
                    Path.Combine("ShooterGame", "Binaries", "Win64", "ArkAscended.exe"),
                    Path.Combine("Binaries", "Win64", "ArkAscended.exe"),
                    Path.Combine("Win64", "ArkAscended.exe"),
                    "ArkAscended.exe"
                };
                for (int i = 0; i < rels.Length; i++)
                {
                    string p = Path.Combine(dir, rels[i]);
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return "";
        }

        private static string GameDirFromExe(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return "";
            try
            {
                string win64 = Path.GetDirectoryName(exe) ?? "";
                string binaries = Path.GetDirectoryName(win64) ?? "";
                string shooter = Path.GetDirectoryName(binaries) ?? "";
                string root = Path.GetDirectoryName(shooter) ?? "";
                if (!string.IsNullOrEmpty(root) &&
                    string.Equals(Path.GetFileName(win64), "Win64", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileName(binaries), "Binaries", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetFileName(shooter), "ShooterGame", StringComparison.OrdinalIgnoreCase))
                    return root;
                return win64;
            }
            catch { return ""; }
        }

        private static string LoadGameExe()
        {
            try
            {
                Dictionary<string, object> cfg = LoadConfig();
                if (cfg.ContainsKey("gameExe") && cfg["gameExe"] != null)
                {
                    string p = Convert.ToString(cfg["gameExe"]).Trim();
                    if (p.Length > 0 && File.Exists(p)) return p;
                }
            }
            catch { }
            string auto = AutoFindGameExe();
            if (!string.IsNullOrEmpty(auto)) { SaveGameExe(auto); return auto; }
            return "";
        }

        private static void SaveGameExe(string exe)
        {
            Dictionary<string, object> cfg = LoadConfig();
            cfg["gameExe"] = exe ?? "";
            SaveConfig(cfg);
        }

        private static string AutoFindGameExe()
        {
            string rel = Path.Combine("steamapps", "common", "ARK Survival Ascended", "ShooterGame", "Binaries", "Win64", "ArkAscended.exe");
            try
            {
                string steam = "";
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    if (k != null) steam = Convert.ToString(k.GetValue("SteamPath") ?? "");
                }
                if (string.IsNullOrEmpty(steam))
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
                    {
                        if (k != null) steam = Convert.ToString(k.GetValue("InstallPath") ?? "");
                    }
                }
                if (string.IsNullOrEmpty(steam)) return "";
                steam = steam.Replace('/', '\\').TrimEnd('\\');
                List<string> libs = new List<string>();
                libs.Add(steam);
                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                {
                    string text = File.ReadAllText(vdf, Encoding.UTF8);
                    MatchCollection ms = Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\"");
                    for (int i = 0; i < ms.Count; i++)
                    {
                        string p = ms[i].Groups[1].Value.Replace("\\\\", "\\").Replace('/', '\\').TrimEnd('\\');
                        if (!string.IsNullOrEmpty(p) && !libs.Contains(p)) libs.Add(p);
                    }
                }
                for (int i = 0; i < libs.Count; i++)
                {
                    string exe = Path.Combine(libs[i], rel);
                    if (File.Exists(exe)) return exe;
                }
            }
            catch { }
            return "";
        }
    }
}
