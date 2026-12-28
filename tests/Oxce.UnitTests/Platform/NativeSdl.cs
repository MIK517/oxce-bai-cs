using Xunit;

namespace Oxce.UnitTests.Platform;

/// <summary>The tests that use SDL's own library: one class after the other, without a window on the screen or a sound.</summary>
[CollectionDefinition(Name)]
public sealed class NativeSdl
{
    public const string Name = "Native SDL";

    /// <summary>An audio driver that SDL does not have, so that only a test that asks for the dummy one opens a device.</summary>
    private const string NoAudioDriver = "none-in-tests";

    /// <summary>Called before the first use of SDL in a test: SDL takes the environment once, when any part of it is first used.</summary>
    public static void Require()
    {
        // The library is beside the tests only where a pinned one is staged for the application, on Windows.
        Assert.SkipUnless(OperatingSystem.IsWindows() && File.Exists(Path.Combine(AppContext.BaseDirectory, "SDL3.dll")), "SDL3.dll is not staged beside the tests.");
        Environment.SetEnvironmentVariable("SDL_VIDEO_DRIVER", "dummy");
        Environment.SetEnvironmentVariable("SDL_RENDER_DRIVER", "software");
        Environment.SetEnvironmentVariable("SDL_AUDIO_DRIVER", NoAudioDriver);
    }
}
