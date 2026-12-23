using System.Reflection;

namespace EdgeNap.Core
{
    internal static class AppInfo
    {
        public const string Name = "EdgeNap";
        public const string ProjectUrl = "https://github.com/3dnxstudio/EdgeNap";

        public static string Version =>
            Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
    }
}
