using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace BatchInstaller
{
    // ============================================================
    //  Core.cs —— 公共运行时助手
    //  · Proc     统一"启动外部进程并等待/捕获输出"（全项目唯一实现，
    //             带异步读管道 + 超时保护，杜绝管道缓冲死锁与界面卡死）
    //  · Net      带进度/超时/缓存复用的下载器
    //  · Prefs    用户偏好持久化（安装目录、窗口位置等）
    //  · Fmt      大小/耗时等格式化工具
    // ============================================================

    // ---------------- 进程 ----------------
    internal static class Proc
    {
        // 运行进程并等待退出码。createNoWindow=true 时隐藏窗口并异步丢弃输出（防管道死锁）
        public static int Run(string file, string args, bool createNoWindow, int timeoutMs, string workDir)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args ?? "");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = createNoWindow;
                if (createNoWindow)
                {
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                    Encoding enc = Gbk();
                    psi.StandardOutputEncoding = enc;
                    psi.StandardErrorEncoding = enc;
                }
                string dir = workDir;
                if (string.IsNullOrEmpty(dir)) dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
                using (Process p = Process.Start(psi))
                {
                    if (createNoWindow)
                    {
                        try { p.BeginOutputReadLine(); p.BeginErrorReadLine(); } catch { }
                    }
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        return -999;
                    }
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                App.LogLine("进程启动失败: " + file + " :: " + ex.Message);
                return -1;
            }
        }

        // 捕获控制台输出（默认 GBK/936，兼容中文系统），超时自动结束
        public static string Capture(string file, string args, int timeoutMs, Encoding enc, string workDir)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args ?? "");
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                enc = enc ?? Gbk();
                psi.StandardOutputEncoding = enc;
                psi.StandardErrorEncoding = enc;
                string dir = workDir;
                if (string.IsNullOrEmpty(dir)) dir = Path.GetDirectoryName(file);
                if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
                using (Process p = Process.Start(psi))
                {
                    StringBuilder so = new StringBuilder();
                    StringBuilder se = new StringBuilder();
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) { lock (so) so.AppendLine(e.Data); } };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) { lock (se) se.AppendLine(e.Data); } };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        p.WaitForExit(2000);
                        return "执行超时(" + (timeoutMs / 1000) + " 秒)";
                    }
                    string o = so.ToString();
                    string e2 = se.ToString();
                    if (o.Trim().Length == 0 && e2.Trim().Length > 0) return e2;
                    if (e2.Trim().Length > 0) return o + Environment.NewLine + e2;
                    return o;
                }
            }
            catch (Exception ex) { return "执行失败: " + ex.Message; }
        }

        // 便捷重载：无工作目录、GBK 编码
        public static string Capture(string file, string args, int timeoutMs)
        {
            return Capture(file, args, timeoutMs, Gbk(), null);
        }

        public static Encoding Gbk()
        {
            try { return Encoding.GetEncoding(936); } catch { return Encoding.Default; }
        }

        public static readonly Encoding Utf8 = Encoding.UTF8;
    }

    // ---------------- 下载 ----------------
    internal static class Net
    {
        // 下载 url 到 dest；onProgress 接收进度文本；返回本地路径或 null（失败/超时）
        public static string Download(string url, string dest, Action<string> onProgress, int timeoutMs)
        {
            try
            {
                using (System.Net.WebClient wc = new System.Net.WebClient())
                {
                    try { wc.Proxy = System.Net.WebRequest.GetSystemWebProxy(); } catch { }
                    try { wc.Headers.Add("User-Agent", "BatchInstaller/6.7"); } catch { }
                    bool failed = false;
                    string failMsg = null;
                    using (System.Threading.ManualResetEvent doneEvent = new System.Threading.ManualResetEvent(false))
                    {
                        wc.DownloadFileCompleted += delegate(object s, System.ComponentModel.AsyncCompletedEventArgs e)
                        {
                            if (e.Error != null) { failed = true; failMsg = e.Error.Message; }
                            doneEvent.Set();
                        };
                        DateTime start = DateTime.Now;
                        long lastBytes = 0;
                        DateTime lastTime = start;
                        wc.DownloadProgressChanged += delegate(object s, System.Net.DownloadProgressChangedEventArgs e)
                        {
                            if (onProgress == null) return;
                            DateTime now = DateTime.Now;
                            double secs = (now - lastTime).TotalSeconds;
                            double speed = secs > 0.2 ? (e.BytesReceived - lastBytes) / secs / 1024.0 / 1024.0 : 0;
                            if (secs >= 0.5) { lastBytes = e.BytesReceived; lastTime = now; }
                            string total = e.TotalBytesToReceive > 0 ? Fmt.Size((long)e.TotalBytesToReceive) : "大小未知";
                            string txt = "下载中 " + e.ProgressPercentage + "%  " + Fmt.Size(e.BytesReceived) + " / " + total;
                            if (speed > 0.05) txt += "  " + speed.ToString("F1") + " MB/s";
                            onProgress(txt);
                        };
                        wc.DownloadFileAsync(new Uri(url), dest);
                        int waitMs = timeoutMs > 0 ? timeoutMs : 60 * 60 * 1000;
                        if (!doneEvent.WaitOne(waitMs))
                        {
                            try { wc.CancelAsync(); } catch { }
                            try { if (File.Exists(dest)) File.Delete(dest); } catch { }
                            App.LogLine("下载超时: " + url);
                            return null;
                        }
                    }
                    if (failed)
                    {
                        App.LogLine("下载失败: " + url + " :: " + failMsg);
                        try { if (File.Exists(dest)) File.Delete(dest); } catch { }
                        return null;
                    }
                    if (File.Exists(dest) && new FileInfo(dest).Length > 10000) return dest;
                    try { if (File.Exists(dest)) File.Delete(dest); } catch { }
                    return null;
                }
            }
            catch (Exception ex)
            {
                App.LogLine("下载异常: " + url + " :: " + ex.Message);
                return null;
            }
        }
    }

    // ---------------- 偏好 ----------------
    internal static class Prefs
    {
        private const string Key = @"Software\BatchInstaller\App";

        public static string Get(string name, string def)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Key))
                {
                    if (k == null) return def;
                    object v = k.GetValue(name);
                    return v == null ? def : v.ToString();
                }
            }
            catch { return def; }
        }

        public static void Set(string name, string value)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    if (k != null) k.SetValue(name, value ?? "", RegistryValueKind.String);
                }
            }
            catch { }
        }
    }

    // ---------------- 格式化 ----------------
    internal static class Fmt
    {
        public static string Size(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / 1024.0 / 1024 / 1024).ToString("F2") + " GB";
            if (bytes >= 1024 * 1024) return (bytes / 1024.0 / 1024).ToString("F1") + " MB";
            if (bytes >= 1024) return (bytes / 1024.0).ToString("F0") + " KB";
            return bytes + " B";
        }
    }

    // ---------------- 重试助手 ----------------
    internal static class Retry
    {
        // 执行 action，失败时按间隔重试，最多 retries 次
        public static bool Do(Action action, int retries, int intervalMs, string logPrefix)
        {
            for (int i = 0; i <= retries; i++)
            {
                try
                {
                    action();
                    return true;
                }
                catch (Exception ex)
                {
                    if (i < retries)
                    {
                        App.LogLine((logPrefix ?? "操作") + "失败（第 " + (i + 1) + " 次）：" + ex.Message + "，" + intervalMs / 1000 + " 秒后重试...");
                        System.Threading.Thread.Sleep(intervalMs);
                    }
                    else
                    {
                        App.LogLine((logPrefix ?? "操作") + "重试 " + retries + " 次后仍失败：" + ex.Message);
                    }
                }
            }
            return false;
        }
    }
}
