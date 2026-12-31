using System.Runtime.InteropServices;

namespace Oxce.Platform.Sdl;

internal static partial class SdlNative
{
    internal const uint InitAudio = 0x00000010;
    internal const uint InitVideo = 0x00000020;
    internal const int TextureAccessStreaming = 1;
    internal const int ScaleModeNearest = 0;
    internal const ulong WindowResizable = 0x0000000000000020;
    internal const ulong WindowFullscreen = 0x0000000000000001;
    internal const ulong WindowBorderless = 0x0000000000000010;
    internal const ulong WindowHighPixelDensity = 0x0000000000002000;
    internal const int WindowPositionCentered = 0x2FFF0000;
    internal const int WindowPositionUndefined = 0x1FFF0000;

    /// <summary>SDL_FLASH_BRIEFLY.</summary>
    internal const int FlashBriefly = 1;

    internal const uint PixelFormatRgba32LittleEndian = 0x16762004;
    internal const uint PixelFormatRgba32BigEndian = 0x16462004;
    internal const uint EventQuit = 0x100;
    internal const uint EventWindowFirst = 0x202;
    internal const uint EventWindowResized = 0x206;
    internal const uint EventWindowMinimized = 0x209;
    internal const uint EventWindowMaximized = 0x20a;
    internal const uint EventWindowRestored = 0x20b;
    internal const uint EventWindowFocusGained = 0x20e;
    internal const uint EventWindowFocusLost = 0x20f;
    internal const uint EventWindowCloseRequested = 0x210;
    internal const uint EventWindowLast = 0x21a;
    internal const uint EventKeyDown = 0x300;
    internal const uint EventKeyUp = 0x301;
    internal const uint EventTextInput = 0x303;
    internal const uint EventMouseMotion = 0x400;
    internal const uint EventMouseButtonDown = 0x401;
    internal const uint EventMouseButtonUp = 0x402;
    internal const uint EventMouseWheel = 0x403;
    internal const uint EventRenderTargetsReset = 0x2000;
    internal const uint EventRenderDeviceReset = 0x2001;
    internal const uint MouseWheelFlipped = 1;

    private const string LibraryName = "SDL3";

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_InitSubSystem(uint initFlags);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_QuitSubSystem(uint initFlags);

    [LibraryImport(LibraryName, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetHintWithPriority(string name, string value, int priority);

    [LibraryImport(LibraryName)]
    internal static unsafe partial IntPtr SDL_OpenAudioDeviceStream(
        uint deviceId,
        SdlAudioSpec* specification,
        IntPtr callback,
        IntPtr userData);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_PutAudioStreamData(IntPtr stream, IntPtr buffer, int length);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_ResumeAudioStreamDevice(IntPtr stream);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_DestroyAudioStream(IntPtr stream);

    [LibraryImport(LibraryName, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr SDL_CreateWindow(string title, int width, int height, ulong flags);

    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_IOFromConstMem(IntPtr memory, nuint size);

    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_LoadPNG_IO(IntPtr source, [MarshalAs(UnmanagedType.I1)] bool closeSource);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetWindowIcon(IntPtr window, IntPtr icon);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_DestroySurface(IntPtr surface);

    [LibraryImport(LibraryName)]
    internal static partial ulong SDL_GetTicks();

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetWindowFullscreen(IntPtr window, [MarshalAs(UnmanagedType.I1)] bool fullscreen);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetWindowBordered(IntPtr window, [MarshalAs(UnmanagedType.I1)] bool bordered);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetWindowResizable(IntPtr window, [MarshalAs(UnmanagedType.I1)] bool resizable);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetWindowPosition(IntPtr window, int x, int y);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetWindowSize(IntPtr window, int width, int height);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetWindowMinimumSize(IntPtr window, int minimumWidth, int minimumHeight);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SyncWindow(IntPtr window);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_GetWindowSize(IntPtr window, out int width, out int height);

    [LibraryImport(LibraryName)]
    internal static partial uint SDL_GetDisplayForWindow(IntPtr window);

    /// <summary>A <see cref="SdlDisplayMode"/> that SDL owns, or null.</summary>
    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_GetDesktopDisplayMode(uint display);

    /// <summary>An array of pointers to <see cref="SdlDisplayMode"/>, freed by <see cref="SDL_free"/>, or null.</summary>
    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_GetFullscreenDisplayModes(uint display, out int count);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_free(IntPtr memory);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_GetRenderOutputSize(IntPtr renderer, out int width, out int height);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_RenderTexture(
        IntPtr renderer,
        IntPtr texture,
        IntPtr sourceRectangle,
        in SdlFRect destinationRectangle);

    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_CreateRenderer(IntPtr window, IntPtr name);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_StartTextInput(IntPtr window);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_StopTextInput(IntPtr window);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_HideCursor();

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_FlashWindow(IntPtr window, int operation);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_WarpMouseInWindow(IntPtr window, float x, float y);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetWindowMouseGrab(IntPtr window, [MarshalAs(UnmanagedType.I1)] bool grabbed);

    [LibraryImport(LibraryName)]
    internal static partial uint SDL_GetMouseState(out float x, out float y);

    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_CreateTexture(
        IntPtr renderer,
        uint format,
        int access,
        int width,
        int height);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_SetTextureScaleMode(IntPtr texture, int scaleMode);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_PollEvent(ref SdlEvent sdlEvent);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_UpdateTexture(IntPtr texture, IntPtr rectangle, IntPtr pixels, int pitch);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_RenderClear(IntPtr renderer);

    [LibraryImport(LibraryName)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static partial bool SDL_RenderPresent(IntPtr renderer);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_DestroyTexture(IntPtr texture);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_DestroyRenderer(IntPtr renderer);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_DestroyWindow(IntPtr window);

    [LibraryImport(LibraryName)]
    internal static partial void SDL_Delay(uint milliseconds);

    [LibraryImport(LibraryName)]
    internal static partial int SDL_GetVersion();

    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_GetCurrentVideoDriver();

    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_GetCurrentAudioDriver();

    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_GetRendererName(IntPtr renderer);

    [LibraryImport(LibraryName)]
    internal static partial IntPtr SDL_GetError();

    internal static string GetError() =>
        Marshal.PtrToStringUTF8(SDL_GetError()) ?? "SDL did not provide an error message";
}

/// <summary>SDL_DisplayMode.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SdlDisplayMode
{
    internal uint Display;
    internal uint Format;
    internal int W;
    internal int H;
    internal float PixelDensity;
    internal float RefreshRate;
    internal int RefreshRateNumerator;
    internal int RefreshRateDenominator;
    internal IntPtr Internal;
}

/// <summary>SDL_FRect.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SdlFRect
{
    internal float X;
    internal float Y;
    internal float W;
    internal float H;
}
