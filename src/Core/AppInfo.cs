using System.Reflection;

namespace OnScreenKeyboard
{
    /// <summary>Facts about the program itself.</summary>
    internal static class AppInfo
    {
        /// <summary>
        /// The version of the program as people see it ("1.1.2"): the <c>Version</c> of the .csproj, which the installer also reads
        /// from the exe. Major.minor.patch, without the fourth number.
        /// </summary>
        public static string Version
        {
            get
            {
                var v = typeof(AppInfo).Assembly.GetName().Version;
                return v == null ? "" : $"{v.Major}.{v.Minor}.{System.Math.Max(v.Build, 0)}";
            }
        }
    }
}
