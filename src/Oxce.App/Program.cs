using Oxce.Core.Compatibility;
using Oxce.Engine.Audio;
using Oxce.Platform.Sdl;
using Oxce.Rendering;
using System.Globalization;

const string InputModeOption = "--input-mode=";
const string UserFolderOption = "--user-folder=";
var validationMode = InputValidationMode.Strict;
string? userFolderArgument = null;
while (args.Length != 0)
{
    if (args[0].StartsWith(InputModeOption, StringComparison.Ordinal))
    {
        if (!InputValidationModes.TryParse(args[0][InputModeOption.Length..], out validationMode))
        {
            Console.Error.WriteLine("--input-mode must be 'strict' or 'compatibility'.");
            Environment.ExitCode = 2;
            return;
        }
    }
    else if (args[0].StartsWith(UserFolderOption, StringComparison.Ordinal))
    {
        userFolderArgument = args[0][UserFolderOption.Length..];
        if (userFolderArgument.Length == 0)
        {
            Console.Error.WriteLine("--user-folder needs a path.");
            Environment.ExitCode = 2;
            return;
        }
    }
    else break;
    args = args[1..];
}

if (args is ["--campaign-sdl", var installationRoot, var masterId, var addOnId, var destination, .. var rest] &&
    rest is [] or ["--load"])
{
    Environment.ExitCode = CampaignSdlCommand.Run(installationRoot, masterId, addOnId, destination, validationMode,
        loadAtStart: rest.Length == 1, userFolderArgument: userFolderArgument);
    return;
}

if (args is ["--campaign-sdl-smoke", var smokeRoot, var smokeMaster, var smokeAddOn])
{
    if (!GameCommand.HasSmokeFolder([], userFolderArgument, Console.Error))
    {
        Environment.ExitCode = 2;
        return;
    }
    Environment.ExitCode = CampaignSdlCommand.RunSmoke(smokeRoot, smokeMaster, smokeAddOn, validationMode, userFolderArgument);
    return;
}

if (args.Length == 1 && string.Equals(args[0], "--sdl-audio-smoke", StringComparison.Ordinal))
{
    const int sampleRate = 22_050;
    const int toneFrames = sampleRate / 4;
    var samples = new short[toneFrames];
    for (var frame = 0; frame < samples.Length; frame++)
    {
        samples[frame] = (short)Math.Round(
            Math.Sin(2 * Math.PI * 440 * frame / sampleRate) * short.MaxValue / 8,
            MidpointRounding.AwayFromZero);
    }

    using var mixer = new ManagedAudioMixer(sampleRate);
    using var playback = mixer.Play(
        new PcmAudioClip(samples, sampleRate, channels: 1),
        new AudioPlaybackOptions(AudioBus.UserInterface));
    if (!SdlAudioPlaybackDevice.TryOpen(mixer, out var audioDevice, out var error))
    {
        Console.Error.WriteLine($"SDL3 audio smoke could not open a playback device: {error}");
        Environment.ExitCode = 1;
        return;
    }

    using (audioDevice)
    {
        Console.WriteLine($"Platform: {Environment.OSVersion.Platform} {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}");
        Console.WriteLine($"SDL version: {SdlRuntimeInfo.Version}");
        Console.WriteLine($"SDL audio driver: {SdlRuntimeInfo.CurrentAudioDriver ?? "unknown"}");
        Thread.Sleep(TimeSpan.FromMilliseconds(500));
        if (audioDevice.HasCallbackFailure)
        {
            Console.Error.WriteLine("SDL3 audio callback reported a mixing or stream failure.");
            Environment.ExitCode = 1;
            return;
        }
    }

    Console.WriteLine("SDL3 managed-mixer audio stream completed.");
    return;
}

if (args.Length == 1 && string.Equals(args[0], "--sdl-smoke", StringComparison.Ordinal))
{
    const int width = 160;
    const int height = 100;
    var surface = new IndexedSurface(width, height);
    for (var y = 0; y < height; ++y)
    {
        var row = surface.GetRow(y);
        for (var x = 0; x < width; ++x)
        {
            row[x] = (byte)((x + y) & 0xff);
        }
    }

    var diagnostics = SdlIndexedFramePresenter.ShowFrame(
        surface,
        IndexedPalette.CreateGrayscale(),
        "OXCE .NET SDL3 event-loop smoke",
        scale: 4,
        duration: TimeSpan.FromSeconds(2));
    Console.WriteLine($"Platform: {Environment.OSVersion.Platform} {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}");
    Console.WriteLine($"SDL version: {diagnostics.SdlVersion}");
    Console.WriteLine($"SDL video driver: {diagnostics.VideoDriver}");
    Console.WriteLine($"SDL renderer: {diagnostics.Renderer}");
    Console.WriteLine($"SDL ticks: {diagnostics.TickCount}");
    Console.WriteLine($"SDL presented frames: {diagnostics.PresentedFrameCount}");
    Console.WriteLine($"SDL suppressed presentations: {diagnostics.SuppressedPresentationCount}");
    Console.WriteLine($"SDL average presentation us: {diagnostics.AveragePresentationDuration.TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}");
    Console.WriteLine($"SDL maximum presentation us: {diagnostics.MaximumPresentationDuration.TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}");
    Console.WriteLine($"SDL average upload us: {diagnostics.AverageUploadDuration.TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}");
    Console.WriteLine($"SDL maximum upload us: {diagnostics.MaximumUploadDuration.TotalMicroseconds.ToString("F3", CultureInfo.InvariantCulture)}");
    Console.WriteLine("SDL3 indexed-window event loop completed.");
    return;
}

// Everything else is the game's own command line; a developer command that does not match gets the usage.
var menuSmoke = args is ["--sdl-menu-smoke", ..];
if (menuSmoke)
{
    args = args[1..];
    if (!GameCommand.HasSmokeFolder(args, userFolderArgument, Console.Error))
    {
        Environment.ExitCode = 2;
        return;
    }
}
if (menuSmoke || args.Length == 0 || !args[0].StartsWith("--campaign-sdl", StringComparison.Ordinal) && !args[0].StartsWith("--sdl-", StringComparison.Ordinal))
{
    using var log = new GameLog(Console.Error);
    Environment.ExitCode = GameStart.Begin(args, log, Console.Out, Console.Error, out var startExitCode, userFolderArgument: userFolderArgument) is { } start
        ? GameCommand.Run(start, menuSmoke)
        : startExitCode;
    return;
}

Console.WriteLine("OXCE .NET compatibility port");
Console.WriteLine("Use --sdl-smoke to run the indexed-window SDL3 event-loop smoke test.");
Console.WriteLine("Use --sdl-audio-smoke to run the SDL3 managed-mixer playback smoke test.");
Console.WriteLine("Use --campaign-sdl <installation> <master> <add-on|-> <save|-> [--load] to run the campaign view;");
Console.WriteLine("--load starts from the save instead of a new campaign.");
Console.WriteLine("Use --campaign-sdl-smoke <installation> <master> <add-on|-> for an unattended geoscape window run.");
Console.WriteLine("Use --sdl-menu-smoke [game options] for an unattended run of the full flow: the options, a restart from the mod list, a new campaign saved, its options changed and abandoned, its save loaded, then a battle save of the master's folder, whose battle it aborts and closes.");
Console.WriteLine("Both unattended runs save options, so they need a user folder of their own: --user-folder=<path>, or -user in the game options.");
Console.WriteLine("Without one of these commands the game itself starts; use -help for its options.");
Console.WriteLine("Prefix --user-folder=<path> to force the folder of options.cfg and the saves; otherwise it is the first usable of the application folder's user subfolder,");
Console.WriteLine("the per-user data folder's oxce-bai-cs subfolder and ~/.oxce-bai-cs, preferring one that already exists.");
Console.WriteLine("Prefix --input-mode=compatibility to accept malformed mod input like the reference engine;");
Console.WriteLine("the default --input-mode=strict rejects it. The game itself always accepts it.");
Console.WriteLine("Both prefixes must come before every other argument.");
