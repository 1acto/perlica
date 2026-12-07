using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Perlica.Core;

/// <summary>Tells whether any process is running from inside a game folder.</summary>
[SupportedOSPlatform("windows")]
public static partial class ProcessMonitor
{
    private const uint QueryLimitedInformation = 0x1000;

    /// <summary>Image paths of all processes we are allowed to query.</summary>
    public static IReadOnlyList<string> RunningImagePaths()
    {
        var result = new List<string>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                var path = ImagePath(p.Id);
                if (path is not null) result.Add(path);
            }
        }
        return result;
    }

    public static bool IsRunningFrom(string folder, IReadOnlyList<string> imagePaths)
    {
        var prefix = folder.TrimEnd('\\') + "\\";
        return imagePaths.Any(p => p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    private static string? ImagePath(int pid)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, (uint)pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            var buffer = new StringBuilder(1024);
            var size = (uint)buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
        finally { CloseHandle(handle); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
}
