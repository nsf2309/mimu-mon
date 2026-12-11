using System.Diagnostics;
using System.ServiceProcess;
using MimuMon.Core.Models;

namespace MimuMon.Core.Service;

public static class WindowsServiceManager
{
    public static bool IsInstalled()
    {
        try
        {
            return ServiceController.GetServices().Any(s =>
                s.ServiceName.Equals(AppInfo.ServiceName, StringComparison.OrdinalIgnoreCase));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Machine status key for UI localization: not_installed / running / stopped / …</summary>
    public static string GetStatusKey()
    {
        try
        {
            if (!IsInstalled()) return "not_installed";
            using var sc = new ServiceController(AppInfo.ServiceName);
            return sc.Status switch
            {
                ServiceControllerStatus.Running => "running",
                ServiceControllerStatus.Stopped => "stopped",
                ServiceControllerStatus.StartPending => "starting",
                ServiceControllerStatus.StopPending => "stopping",
                _ => "unknown"
            };
        }
        catch
        {
            return "unknown";
        }
    }

    public static string GetStatus() => GetStatusKey();

    public static bool IsRunning()
    {
        try
        {
            if (!IsInstalled()) return false;
            using var sc = new ServiceController(AppInfo.ServiceName);
            return sc.Status == ServiceControllerStatus.Running;
        }
        catch
        {
            return false;
        }
    }

    public static void Install(string exePath, bool autoStart)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            throw new FileNotFoundException("服务可执行文件不存在", exePath);

        if (IsInstalled())
        {
            SetStartType(autoStart);
            return;
        }

        var start = autoStart ? "auto" : "demand";
        RunSc($"create \"{AppInfo.ServiceName}\" binPath= \"\\\"{exePath}\\\"\" start= {start} DisplayName= \"{AppInfo.DisplayName}\"");
        RunSc($"description \"{AppInfo.ServiceName}\" \"Lightweight local resource monitor API\"");
    }

    public static void Uninstall()
    {
        if (!IsInstalled()) return;
        try { Stop(); } catch { /* ignore */ }
        RunSc($"delete \"{AppInfo.ServiceName}\"");
    }

    public static void SetStartType(bool autoStart)
    {
        if (!IsInstalled()) return;
        var start = autoStart ? "auto" : "demand";
        RunSc($"config \"{AppInfo.ServiceName}\" start= {start}");
    }

    public static void Start()
    {
        if (!IsInstalled()) throw new InvalidOperationException("服务未安装");
        using var sc = new ServiceController(AppInfo.ServiceName);
        if (sc.Status == ServiceControllerStatus.Running) return;
        sc.Start();
        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
    }

    public static void Stop()
    {
        if (!IsInstalled()) return;
        using var sc = new ServiceController(AppInfo.ServiceName);
        if (sc.Status == ServiceControllerStatus.Stopped) return;
        sc.Stop();
        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
    }

    public static void Restart()
    {
        try { Stop(); } catch { /* ignore */ }
        Start();
    }

    private static void RunSc(string args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "sc.exe",
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 sc.exe");
        var stdout = p.StandardOutput.ReadToEnd();
        var stderr = p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"sc.exe 失败 ({p.ExitCode}): {stdout}{stderr}".Trim());
    }
}
