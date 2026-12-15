using System.Reflection;

namespace RTMsharp.Infra;

/// <summary>The app's version, read from the assembly (set by &lt;Version&gt; in RTMsharp.csproj).</summary>
public static class AppInfo
{
    private static readonly System.Version V =
        Assembly.GetExecutingAssembly().GetName().Version ?? new System.Version(0, 0);

    /// <summary>"1.4" — MAJOR.MINOR, plus ".PATCH" only when it isn't 0 (e.g. "1.4.1").</summary>
    public static string Version => V.Build > 0 ? $"{V.Major}.{V.Minor}.{V.Build}" : $"{V.Major}.{V.Minor}";

    /// <summary>Window title, e.g. "RTMsharp 1.4".</summary>
    public static string Title => $"RTMsharp {Version}";

    /// <summary>Header line under the name.</summary>
    public static string Subtitle => $"Anarchy Online plugin launcher  ·  v{Version}";
}
