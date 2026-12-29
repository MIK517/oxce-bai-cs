using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;
using Xunit;

namespace Oxce.UnitTests.Architecture;

public sealed class ProjectDependencyTests
{
    private static readonly Dictionary<string, HashSet<string>> AllowedReferences =
        new(StringComparer.Ordinal)
        {
            ["Oxce.App"] = Set(
                "Oxce.Engine",
                "Oxce.Extensions",
                "Oxce.Formats",
                "Oxce.Mods",
                "Oxce.Platform.Sdl",
                "Oxce.Rendering",
                "Oxce.Savegames"),
            ["Oxce.Core"] = Set(),
            ["Oxce.Engine"] = Set("Oxce.Core", "Oxce.Gameplay", "Oxce.Rendering", "Oxce.Resources"),
            ["Oxce.Extensions"] = Set("Oxce.Core", "Oxce.Extensions.Abstractions", "Oxce.Gameplay"),
            ["Oxce.Extensions.Abstractions"] = Set(),
            ["Oxce.Formats"] = Set("Oxce.Core"),
            ["Oxce.Gameplay"] = Set("Oxce.Core", "Oxce.Mods", "Oxce.Scripting"),
            ["Oxce.Mods"] = Set("Oxce.Core", "Oxce.Formats", "Oxce.Scripting"),
            ["Oxce.Platform.Sdl"] = Set("Oxce.Core", "Oxce.Engine", "Oxce.Rendering"),
            ["Oxce.Rendering"] = Set("Oxce.Core"),
            ["Oxce.Resources"] = Set("Oxce.Core", "Oxce.Formats", "Oxce.Mods", "Oxce.Rendering"),
            ["Oxce.Savegames"] = Set("Oxce.Core", "Oxce.Formats", "Oxce.Gameplay", "Oxce.Mods"),
            ["Oxce.Scripting"] = Set("Oxce.Core"),
        };

    [Fact]
    public void ProductionProjectReferencesFollowTheDocumentedArchitecture()
    {
        var graph = ReadProductionGraph();

        Assert.Equal(AllowedReferences.Keys.Order(), graph.Keys.Order());
        foreach (var project in graph)
        {
            var allowed = AllowedReferences[project.Key];
            var unexpected = project.Value.Except(allowed, StringComparer.Ordinal).Order().ToArray();
            Assert.True(
                unexpected.Length == 0,
                $"Project '{project.Key}' has disallowed reference(s): {string.Join(", ", unexpected)}.");
        }

        Assert.Contains("Oxce.Gameplay", graph["Oxce.Savegames"]);
        Assert.DoesNotContain("Oxce.Savegames", graph["Oxce.Gameplay"]);
    }

    [Fact]
    public void ProductionProjectReferenceGraphIsAcyclic()
    {
        var graph = ReadProductionGraph();
        var completed = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<string>();

        foreach (var project in graph.Keys)
        {
            Visit(project, graph, completed, active, path);
        }
    }

    [Fact]
    public void TestManagedExtensionReferencesOnlyPublicAbstractions()
    {
        var project = Path.Combine(Oxce.FixtureSupport.FixturePaths.FindRepositoryRoot(), "tests", "Oxce.TestExtension", "Oxce.TestExtension.csproj");

        Assert.Equal(Set("Oxce.Extensions.Abstractions"), ReadReferences(project));
    }

    /// <summary>
    /// What was reviewed of a package (ADR 0057, "Packages"): of NLayer its decoder of frames, as its reader of files (<c>MpegFile</c>) can be held for ever by a damaged file, and of MeltySynth its synthesizer with its reader of fonts,
    /// behind the port's check of the file, and not its reader of MIDI files. No type of a package leaves the project that uses it.
    /// </summary>
    [Theory]
    [InlineData("NLayer", "IMpegFrame MpegChannelMode MpegFrameDecoder MpegLayer MpegVersion")]
    [InlineData("MeltySynth", "Instrument InstrumentRegion Preset PresetRegion SoundFont SoundFontInfo Synthesizer SynthesizerSettings")]
    public void OnlyTheReviewedPartOfAnAudioPackageIsUsedAndOnlyByTheFormats(string package, string types)
    {
        var reviewed = types.Split(' ');
        var assemblies = Directory.GetFiles(AppContext.BaseDirectory, "Oxce.*.dll").Order(StringComparer.Ordinal).ToArray();
        Assert.Contains(assemblies, static path => Path.GetFileName(path) == "Oxce.App.dll");
        foreach (var path in assemblies) Assert.Equal(Path.GetFileName(path) == "Oxce.Formats.dll" ? reviewed : [], TypesOf(package, path));

        var exposed = typeof(Oxce.Formats.Audio.Mp3Source).Assembly.GetExportedTypes()
            .Where(type => VisibleTypes(type).Any(other => other.Assembly.GetName().Name == package));
        Assert.Empty(exposed);
        // The helper sees the types of members, not only those that a type is made of.
        Assert.Contains(typeof(PEReader), VisibleTypes(typeof(ExposingType)));
    }

    /// <summary>The types that another project meets when it uses this one: its base type and interfaces, and those of its public and protected members. The accessors stand for the properties and the events.</summary>
    private static IEnumerable<Type> VisibleTypes(Type type)
    {
        const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var fields = type.GetFields(declared).Where(static field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly).Select(static field => field.FieldType);
        var methods = type.GetMethods(declared).Cast<MethodBase>().Concat(type.GetConstructors(declared))
            .Where(static method => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly)
            .SelectMany(static method => method.GetParameters().Select(static parameter => parameter.ParameterType).Append((method as MethodInfo)?.ReturnType ?? typeof(void)));
        return type.GetInterfaces().Append(type.BaseType ?? typeof(object)).Concat(fields).Concat(methods).SelectMany(Parts);
    }

    /// <summary>The type itself and those that it is made of, as an array or a list is of its elements'.</summary>
    private static IEnumerable<Type> Parts(Type type) =>
        [type, .. type.HasElementType ? Parts(type.GetElementType()!) : [], .. type.GetGenericArguments().Where(static argument => !argument.IsGenericParameter).SelectMany(Parts)];

    private abstract class ExposingType
    {
        protected abstract IReadOnlyList<PEReader[]> Readers { get; }
    }

    private static string[] TypesOf(string package, string path)
    {
        using var file = new PEReader(File.OpenRead(path));
        var metadata = file.GetMetadataReader();
        return [.. metadata.TypeReferences.Select(metadata.GetTypeReference)
            .Where(type => type.ResolutionScope.Kind == HandleKind.AssemblyReference
                && metadata.GetString(metadata.GetAssemblyReference((AssemblyReferenceHandle)type.ResolutionScope).Name) == package)
            .Select(type => metadata.GetString(type.Name)).Order(StringComparer.Ordinal)];
    }

    private static void Visit(
        string project,
        Dictionary<string, HashSet<string>> graph,
        HashSet<string> completed,
        HashSet<string> active,
        List<string> path)
    {
        if (completed.Contains(project))
        {
            return;
        }

        if (!active.Add(project))
        {
            var cycleStart = path.IndexOf(project);
            var cycle = path.Skip(cycleStart).Append(project);
            Assert.Fail($"Production project reference cycle: {string.Join(" -> ", cycle)}.");
        }

        path.Add(project);
        foreach (var dependency in graph[project])
        {
            Assert.True(graph.ContainsKey(dependency), $"Production project '{dependency}' was not discovered.");
            Visit(dependency, graph, completed, active, path);
        }

        path.RemoveAt(path.Count - 1);
        active.Remove(project);
        completed.Add(project);
    }

    private static Dictionary<string, HashSet<string>> ReadProductionGraph()
    {
        var sourceDirectory = Path.Combine(Oxce.FixtureSupport.FixturePaths.FindRepositoryRoot(), "src");
        return Directory.GetFiles(sourceDirectory, "*.csproj", SearchOption.AllDirectories)
            .ToDictionary(
                projectPath => Path.GetFileNameWithoutExtension(projectPath)
                    ?? throw new InvalidOperationException($"Project '{projectPath}' has no file name."),
                ReadReferences,
                StringComparer.Ordinal);
    }

    private static HashSet<string> ReadReferences(string projectPath)
    {
        var projectDirectory = Path.GetDirectoryName(projectPath)
            ?? throw new InvalidOperationException($"Project '{projectPath}' has no directory.");
        return XDocument.Load(projectPath)
            .Descendants("ProjectReference")
            .Select(reference => reference.Attribute("Include")?.Value)
            .Where(static include => include is not null)
            // MSBuild accepts either separator; normalize so Windows-style paths resolve on every OS.
            .Select(include => Path.GetFullPath(include!.Replace('\\', '/'), projectDirectory))
            .Select(path => Path.GetFileNameWithoutExtension(path)
                ?? throw new InvalidOperationException($"Project reference '{path}' has no file name."))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string> Set(params string[] values) =>
        new HashSet<string>(values, StringComparer.Ordinal);
}
