using System.IO;
using System.Security;
using Microsoft.Win32;

namespace FreeIsland.Services;

/// <summary>
/// Manages launching FreeIsland on Windows startup via the current-user Run registry key.
/// </summary>
public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "FreeIsland";

    public static bool TryGetEnabled(out bool enabled, out string? error)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            enabled = key?.GetValue(ValueName) is string val && !string.IsNullOrWhiteSpace(val);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            enabled = false;
            error = ex.Message;
            return false;
        }
    }

    public static bool SetEnabled(bool enabled, out string? error)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                error = "The current-user startup registry key is unavailable.";
                return false;
            }

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                error = null;
                return true;
            }

            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
            {
                error = "FreeIsland's executable path could not be determined.";
                return false;
            }

            key.SetValue(ValueName, $"\"{exePath}\"");
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            error = ex.Message;
            return false;
        }
    }
}
