using System.Reflection;
using Oxce.Mods.Discovery;
using Oxce.Mods.Loading;

/// <summary>The port's version and the reference engine's whose mods it loads (<c>version.h</c>).</summary>
internal static class GameVersion
{
    /// <summary><c>OPENXCOM_VERSION_ENGINE</c> and <c>OPENXCOM_VERSION_NUMBER</c>, which a mod's required engine is compared with.</summary>
    public static ModEngineIdentity Engine { get; } = new("Extended", "8.6.1.0");

    /// <summary><c>MIN_REQUIRED_RULESET_VERSION_NUMBER</c>: the oldest <c>standard</c> and <c>common</c> folders the main menu accepts.</summary>
    public const string RequiredData = "8.6.0.0";

    private static readonly string Build = typeof(GameVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

    public static string Display { get; } = $"OXCE .NET {Build} (OpenXcom Extended 8.6.1.0)";

    /// <summary>The window's caption (<c>main.cpp</c>'s title), without the commit a build adds to its version.</summary>
    public static string Title { get; } = TitleOf(Build);

    internal static string TitleOf(string build) => $"OXCE .NET {build.Split('+')[0]}";
}
