using Microsoft.Win32;

namespace ICQ6Telegram.Desktop;

/// <summary>
/// Manages Windows user-level auto-start via HKCU\Software\Microsoft\Windows\CurrentVersion\Run.
/// </summary>
public static class AutoStartHelper
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ICQ6Telegram";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled, bool startMinimized)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null) return;

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return;
            }

            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe) || exe.EndsWith("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                var candidate = Path.Combine(AppContext.BaseDirectory, "ICQ6Telegram.exe");
                if (File.Exists(candidate))
                    exe = candidate;
            }
            if (string.IsNullOrWhiteSpace(exe))
                return;

            var cmd = startMinimized ? $"\"{exe}\" --minimized" : $"\"{exe}\"";
            key.SetValue(ValueName, cmd, RegistryValueKind.String);
        }
        catch
        {
        }
    }
}
