using System;
using System.IO;
using System.Reflection;
using System.Security;
using EdgeNap.Core;
using Microsoft.Win32;

namespace EdgeNap.Shell
{
    /// <summary>"Start with Windows", as an ordinary entry of Settings > Apps > Startup.</summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

        private static string Command => $"\"{Assembly.GetExecutingAssembly().Location}\" --tray";

        public static bool IsEnabled
        {
            get
            {
                using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey);
                if (run?.GetValue(AppInfo.Name) == null) return false;

                // Windows notes here that the user switched the entry off in Task Manager: odd means off.
                using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                return !(approved?.GetValue(AppInfo.Name) is byte[] state && state.Length > 0 && (state[0] & 1) == 1);
            }
        }

        public static void Set(bool enabled)
        {
            try
            {
                using RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey);
                if (enabled)
                {
                    run.SetValue(AppInfo.Name, Command);
                    using RegistryKey? approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
                    approved?.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
                }
                else run.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is SecurityException || e is IOException)
            {
                // Locked down by a company policy: the switch simply goes back to its real state.
            }
        }

        /// <summary>Follows the exe when it has been moved to another folder.</summary>
        public static void RefreshPath()
        {
            using RegistryKey? run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(AppInfo.Name) is string command && command != Command && IsEnabled) Set(true);
        }
    }
}
