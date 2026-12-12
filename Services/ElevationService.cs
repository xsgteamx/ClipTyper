using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using ClipTyper.Native;

namespace ClipTyper.Services;

public static class ElevationService
{
    private const int TokenElevationClass = 20;

    public static bool IsCurrentProcessAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 检测指定 PID 进程是否运行在管理员提权上下文中。
    /// 若普通权限调用 OpenProcess 返回 AccessDenied，通常即表示目标进程权限更高。
    /// </summary>
    public static bool IsProcessElevated(uint processId)
    {
        if (processId == 0) return false;

        var handle = Win32Api.OpenProcess(Win32Api.PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (handle == IntPtr.Zero)
        {
            // ERROR_ACCESS_DENIED (5) 常见于低权限进程探测管理员或受保护进程
            return Marshal.GetLastWin32Error() == 5 && !IsCurrentProcessAdmin();
        }

        try
        {
            if (!Win32Api.OpenProcessToken(handle, Win32Api.TOKEN_QUERY, out var tokenHandle))
            {
                return Marshal.GetLastWin32Error() == 5 && !IsCurrentProcessAdmin();
            }

            try
            {
                var size = Marshal.SizeOf<Win32Api.TOKEN_ELEVATION>();
                if (Win32Api.GetTokenInformation(tokenHandle, TokenElevationClass, out var elevation, size, out _))
                {
                    return elevation.TokenIsElevated != 0;
                }
            }
            finally
            {
                Win32Api.CloseHandle(tokenHandle);
            }
        }
        finally
        {
            Win32Api.CloseHandle(handle);
        }

        return false;
    }

    public static bool TryRestartAsAdministrator()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return false;

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            };

            Process.Start(psi);
            return true;
        }
        catch
        {
            // 用户取消 UAC 弹窗或无法提权
            return false;
        }
    }
}
