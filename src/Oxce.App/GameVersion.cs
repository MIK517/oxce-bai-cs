using System.Reflection;
using Oxce.Mods.Discovery;
using Oxce.Mods.Loading;

/// <summary>The port's version and the reference engine's whose mods it loads (<c>version.h</c>).</summary>
internal static class GameVersion
{
    /// <summary><c>OPENXCOM_VERSION_ENGINE</c> and <c>OPENXCOM_VERSION_NUMBER</c>, which a mod's required engine is compared with.</summary>
    public static ModEngineIdentity Engine { get; } = new("Extended", "8.6.1.0");

    public static string Display { get; } =
        $"OXCE .NET {typeof(GameVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion} (OpenXcom Extended 8.6.1.0)";
}
