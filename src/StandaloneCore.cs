using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AshbyApp
{
    internal sealed class BridgeException : Exception
    {
        public BridgeException(string message) : base(message) { }
    }

    internal static class AppPaths
    {
        public static string DataDir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ARKSA-Toolbox", "WebData");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        public static string LogsDir
        {
            get
            {
                string d = Path.Combine(DataDir, "logs");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        public static string LoaderDir
        {
            get
            {
                string d = Path.Combine(DataDir, "runtime_loader");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        public static string LogFile { get { return Path.Combine(LogsDir, "ashby.log"); } }
    }

    internal static class AppLog
    {
        private static readonly object Sync = new object();

        private static void Write(string level, string msg)
        {
            try
            {
                lock (Sync)
                {
                    string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] [" + level + "] " + (msg ?? "") + "\r\n";
                    File.AppendAllText(AppPaths.LogFile, line, Encoding.UTF8);
                }
            }
            catch { }
        }

        public static void Info(string msg) { Write("INFO", msg); }
        public static void Ok(string msg) { Write("OK", msg); }
        public static void Warn(string msg) { Write("WARN", msg); }
        public static void Error(string msg) { Write("ERROR", msg); }
    }

    internal sealed class InjectResult
    {
        public bool Ok;
        public string Message;
        public string DllPath;
        public int Pid;

        public InjectResult(bool ok, string message)
        {
            Ok = ok;
            Message = message ?? "";
        }
    }

    internal static class Injector
    {
        private const uint CREATE_SUSPENDED = 0x00000004;
        private const uint MEM_COMMIT = 0x1000;
        private const uint MEM_RESERVE = 0x2000;
        private const uint MEM_RELEASE = 0x8000;
        private const uint PAGE_EXECUTE_READWRITE = 0x40;
        private const uint WAIT_OBJECT_0 = 0x00000000;
        private const uint WAIT_TIMEOUT = 0x00000102;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public uint dwProcessId;
            public uint dwThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessW(string lpApplicationName, StringBuilder lpCommandLine, IntPtr lpProcessAttributes,
            IntPtr lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags, IntPtr lpEnvironment, string lpCurrentDirectory,
            ref STARTUPINFO lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string lpModuleName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, UIntPtr nSize, out UIntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttribute, UIntPtr dwStackSize, IntPtr lpStartAddress,
            IntPtr lpParameter, uint dwCreationFlags, out uint lpThreadId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeThread(IntPtr hThread, out uint lpExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint ResumeThread(IntPtr hThread);

        [DllImport("ntdll.dll")]
        private static extern int NtAlertResumeThread(IntPtr hThread, out uint previousSuspendCount);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

        private static string LastError()
        {
            int code = Marshal.GetLastWin32Error();
            try { return new Win32Exception(code).Message + "\uff08\u9519\u8bef\u7801 " + code + "\uff09"; }
            catch { return "\u9519\u8bef\u7801 " + code; }
        }

        public static InjectResult LaunchAndInject(string exePath, string dllPath, string readyStatusPath = null, int readyTimeoutMs = 12000)
        {
            if (!File.Exists(exePath)) return new InjectResult(false, "\u627e\u4e0d\u5230\u6e38\u620f\u672c\u4f53\uff1a" + exePath);
            if (!File.Exists(dllPath)) return new InjectResult(false, "\u627e\u4e0d\u5230\u8d26\u53f7\u7ec4\u4ef6\uff1a" + dllPath);
            if (IntPtr.Size != 8) return new InjectResult(false, "\u5f53\u524d\u7a0b\u5e8f\u4e0d\u662f 64 \u4f4d\u7248\u672c\uff0c\u65e0\u6cd5\u6ce8\u5165\u6e38\u620f");
            string exeFull = Path.GetFullPath(exePath);
            string dllFull = Path.GetFullPath(dllPath);
            string exeDir = Path.GetDirectoryName(exeFull);
            STARTUPINFO si = new STARTUPINFO();
            si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
            PROCESS_INFORMATION pi;
            StringBuilder cmd = new StringBuilder("\"" + exeFull + "\"");
            bool created = CreateProcessW(exeFull, cmd, IntPtr.Zero, IntPtr.Zero, false, CREATE_SUSPENDED, IntPtr.Zero, exeDir, ref si, out pi);
            if (!created) return new InjectResult(false, "\u521b\u5efa\u6e38\u620f\u8fdb\u7a0b\u5931\u8d25\uff1a" + LastError());
            try
            {
                string err;
                if (!InjectIntoProcess(pi.hProcess, dllFull, out err))
                {
                    TerminateProcess(pi.hProcess, 1);
                    return new InjectResult(false, "\u8d26\u53f7\u7ec4\u4ef6\u6ce8\u5165\u5931\u8d25\uff1a" + err);
                }
#if ASHBY_DLL_PROXY
                if (!string.IsNullOrEmpty(readyStatusPath))
                {
                    string readyError;
                    if (!WaitProxyReady(readyStatusPath, pi.dwProcessId, readyTimeoutMs > 0 ? readyTimeoutMs : 12000, out readyError))
                    {
                        TerminateProcess(pi.hProcess, 1);
                        return new InjectResult(false, "\u5185\u7f6e\u4ee3\u7406\u5c31\u7eea\u5931\u8d25\uff1a" + readyError);
                    }
                    AppLog.Info("Embedded proxy ready (PID " + pi.dwProcessId + ")");
                }
#endif
                uint previousSuspend = 0;
                int resumeStatus = NtAlertResumeThread(pi.hThread, out previousSuspend);
                if (resumeStatus != 0)
                {
                    TerminateProcess(pi.hProcess, 1);
                    return new InjectResult(false, "\u6ce8\u5165\u6210\u529f\uff0c\u4f46\u6062\u590d\u6e38\u620f\u4e3b\u7ebf\u7a0b\u5931\u8d25\uff1aNTSTATUS 0x" + resumeStatus.ToString("X8"));
                }
                InjectResult ok = new InjectResult(true, "\u6ce8\u5165\u6210\u529f\uff0c\u6e38\u620f\u5df2\u542f\u52a8\uff08PID " + pi.dwProcessId + "\uff09");
                ok.DllPath = dllFull;
                ok.Pid = (int)pi.dwProcessId;
                return ok;
            }
            finally
            {
                CloseHandle(pi.hThread);
                CloseHandle(pi.hProcess);
            }
        }

#if ASHBY_DLL_PROXY
        private static string ProxyReadyErrorText(string raw)
        {
            string r = (raw ?? "").Trim();
            if (r.Length == 0) return "\u7b49\u5f85\u8d85\u65f6";
            if (r.StartsWith("cf api patch failed", StringComparison.OrdinalIgnoreCase)) return "\u6e38\u620f\u5185\u90e8 CurseForge \u63a5\u53e3\u5730\u5740\u672a\u627e\u5230";
            if (r.StartsWith("bind failed", StringComparison.OrdinalIgnoreCase) || r.StartsWith("local addr failed", StringComparison.OrdinalIgnoreCase)) return "\u672c\u5730\u4ee3\u7406\u7aef\u53e3\u7ed1\u5b9a\u5931\u8d25";
            if (r.StartsWith("config read failed", StringComparison.OrdinalIgnoreCase)) return "\u8bfb\u53d6\u5185\u7f6e\u4ee3\u7406\u914d\u7f6e\u5931\u8d25";
            if (r.StartsWith("config parse failed", StringComparison.OrdinalIgnoreCase)) return "\u5185\u7f6e\u4ee3\u7406\u914d\u7f6e\u683c\u5f0f\u9519\u8bef";
            if (r.StartsWith("user info read failed", StringComparison.OrdinalIgnoreCase)) return "\u8bfb\u53d6\u672c\u5730\u767b\u5f55\u51ed\u636e\u5931\u8d25";
            if (r.StartsWith("user info parse failed", StringComparison.OrdinalIgnoreCase)) return "\u672c\u5730\u767b\u5f55\u51ed\u636e\u683c\u5f0f\u9519\u8bef";
            if (r.IndexOf("token", StringComparison.OrdinalIgnoreCase) >= 0) return "\u672a\u627e\u5230\u672c\u5730\u767b\u5f55\u51ed\u636e";
            if (r.IndexOf("panic", StringComparison.OrdinalIgnoreCase) >= 0) return "\u5185\u7f6e\u4ee3\u7406\u5f02\u5e38";
            return r;
        }

        private static bool WaitProxyReady(string statusPath, uint pid, int timeoutMs, out string error)
        {
            error = "";
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs > 0 ? timeoutMs : 12000);
            string lastError = "";
            while (true)
            {
                try
                {
                    if (File.Exists(statusPath))
                    {
                        string text = File.ReadAllText(statusPath, Encoding.UTF8);
                        if (!string.IsNullOrEmpty(text.Trim()))
                        {
                            Dictionary<string, object> obj = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
                            if (obj != null)
                            {
                                uint statusPid = 0;
                                if (obj.ContainsKey("pid") && obj["pid"] != null)
                                {
                                    try { statusPid = Convert.ToUInt32(obj["pid"]); } catch { statusPid = 0; }
                                }
                                if (statusPid == 0 || statusPid == pid)
                                {
                                    bool ready = obj.ContainsKey("ready") && obj["ready"] != null && Convert.ToBoolean(obj["ready"]);
                                    if (ready) return true;
                                    string err = obj.ContainsKey("error") && obj["error"] != null ? Convert.ToString(obj["error"]) : "";
                                    if (!string.IsNullOrEmpty(err))
                                    {
                                        error = ProxyReadyErrorText(err);
                                        return false;
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex) { lastError = ex.Message; }
                if (DateTime.UtcNow >= deadline)
                {
                    error = lastError.Length > 0 ? ("\u8bfb\u53d6\u5c31\u7eea\u72b6\u6001\u5931\u8d25\uff1a" + lastError) : "\u7b49\u5f85\u8d85\u65f6";
                    return false;
                }
                Thread.Sleep(100);
            }
        }
#endif

        private static bool InjectIntoProcess(IntPtr hProcess, string dllPath, out string error)
        {
            error = "";
            IntPtr kernel32 = GetModuleHandleW("kernel32.dll");
            if (kernel32 == IntPtr.Zero) { error = "\u627e\u4e0d\u5230 kernel32.dll\uff1a" + LastError(); return false; }
            IntPtr loadLibrary = GetProcAddress(kernel32, "LoadLibraryW");
            IntPtr getLastError = GetProcAddress(kernel32, "GetLastError");
            if (loadLibrary == IntPtr.Zero || getLastError == IntPtr.Zero) { error = "\u627e\u4e0d\u5230 LoadLibraryW / GetLastError \u5730\u5740\uff1a" + LastError(); return false; }
            byte[] stub = new byte[]
            {
                0x48, 0x83, 0xEC, 0x28,
                0x48, 0x8D, 0x0D, 0x29, 0x00, 0x00, 0x00,
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
                0xFF, 0xD0,
                0x48, 0x85, 0xC0,
                0x75, 0x11,
                0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0,
                0xFF, 0xD0,
                0x48, 0x83, 0xC4, 0x28,
                0xC3,
                0x31, 0xC0,
                0x48, 0x83, 0xC4, 0x28,
                0xC3
            };
            Array.Copy(BitConverter.GetBytes(loadLibrary.ToInt64()), 0, stub, 13, 8);
            Array.Copy(BitConverter.GetBytes(getLastError.ToInt64()), 0, stub, 30, 8);
            byte[] pathBytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            int total = stub.Length + pathBytes.Length;
            IntPtr remote = VirtualAllocEx(hProcess, IntPtr.Zero, (UIntPtr)total, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
            if (remote == IntPtr.Zero) { error = "\u7533\u8bf7\u8fdc\u7a0b\u5185\u5b58\u5931\u8d25\uff1a" + LastError(); return false; }
            try
            {
                UIntPtr written;
                if (!WriteProcessMemory(hProcess, remote, stub, (UIntPtr)stub.Length, out written)) { error = "\u5199\u5165\u6ce8\u5165\u6869\u4ee3\u7801\u5931\u8d25\uff1a" + LastError(); return false; }
                if (!WriteProcessMemory(hProcess, new IntPtr(remote.ToInt64() + stub.Length), pathBytes, (UIntPtr)pathBytes.Length, out written)) { error = "\u5199\u5165 DLL \u8def\u5f84\u5931\u8d25\uff1a" + LastError(); return false; }
                uint threadId;
                IntPtr hThread = CreateRemoteThread(hProcess, IntPtr.Zero, UIntPtr.Zero, remote, IntPtr.Zero, 0, out threadId);
                if (hThread == IntPtr.Zero) { error = "\u521b\u5efa\u6ce8\u5165\u7ebf\u7a0b\u5931\u8d25\uff1a" + LastError(); return false; }
                try
                {
                    uint wait = WaitForSingleObject(hThread, 15000);
                    if (wait == WAIT_TIMEOUT) { error = "DLL \u52a0\u8f7d\u8d85\u65f6\uff0815 \u79d2\uff09"; return false; }
                    if (wait != WAIT_OBJECT_0) { error = "\u7b49\u5f85\u6ce8\u5165\u7ebf\u7a0b\u5931\u8d25\uff1a" + LastError(); return false; }
                    uint exitCode;
                    if (!GetExitCodeThread(hThread, out exitCode)) { error = "\u8bfb\u53d6\u6ce8\u5165\u7ed3\u679c\u5931\u8d25\uff1a" + LastError(); return false; }
                    if (exitCode != 0) { error = "DLL \u52a0\u8f7d\u5931\u8d25\uff08Win32 \u9519\u8bef\u7801 " + exitCode + "\uff09"; return false; }
                    return true;
                }
                finally { CloseHandle(hThread); }
            }
            finally { VirtualFreeEx(hProcess, remote, UIntPtr.Zero, MEM_RELEASE); }
        }
    }
}
