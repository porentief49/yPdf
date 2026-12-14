using System.Globalization;
using System.Reflection;

namespace YPdf.App.Services;

public static class ReleaseInfo {
    public static string VersionText(Version? version) {
        if (version is null) {
            return "Version unavailable";
        }

        return version.Minor == 0 && version.Build == 0 && version.Revision <= 0
            ? $"Version v{version.Major}"
            : $"Version {version}";
    }

    public static string DateText(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
            ? $"Released {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"
            : "Release date unavailable";

    public static string? GetReleaseDate(Assembly assembly) =>
        assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == "ReleaseDate")?.Value;
}
