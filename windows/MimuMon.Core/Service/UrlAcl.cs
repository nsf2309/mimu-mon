using System.Diagnostics;
using MimuMon.Core.Http;

namespace MimuMon.Core.Service;

public static class UrlAcl
{
    public static void Ensure(string bind, int port)
    {
        var prefix = ApiServer.BuildPrefix(bind, port);
        // netsh expects trailing slash URL like http://+:18888/
        RunNetsh($"http delete urlacl url={prefix}");
        RunNetsh($"http add urlacl url={prefix} user=Everyone");
    }

    private static void RunNetsh(string args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "netsh",
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        if (p is null) return;
        p.WaitForExit(10000);
        // ignore non-zero: delete may fail if missing; add may fail if exists
    }
}
