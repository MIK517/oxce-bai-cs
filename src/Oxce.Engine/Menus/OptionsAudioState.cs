using Oxce.Core.Options;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Resources;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>OptionsAudioState</c>: the volumes, the preferred formats and the mute in the background. The options are stored and the volumes told to
/// the application while a slider moves; the sound's and the interface's sliders play a sample when they are let go.
/// </summary>
public sealed class OptionsAudioState : OptionsBaseState
{
    private const string PageCategory = "audioMenu";

    /// <summary><c>SDL_MIX_MAXVOLUME</c>.</summary>
    private const int MaximumVolume = 128;

    // musFormats by Mix_GetMusicType, whose MUS_NONE stands for AdLib too, which SDL_mixer does not know of.
    private static string NameOf(RuntimeMusicFormat? format) => format switch
    {
        RuntimeMusicFormat.Flac => "FLAC",
        RuntimeMusicFormat.Ogg => "OGG",
        RuntimeMusicFormat.Mp3 => "MP3",
        RuntimeMusicFormat.Wave => "WAV",
        RuntimeMusicFormat.Midi => "MIDI",
        _ => "Adlib",
    };

    // One that lies elsewhere has its folder's name too, as the user's folder may have a file of the same name.
    private static string NameOfFont(string font) => Path.GetFileName(Path.GetDirectoryName(font)) is { Length: > 0 } folder ? $"{folder}/{Path.GetFileName(font)}" : font;

    // sndFormats, by RuntimeSoundFormat.
    private static readonly string[] SoundFormats = ["?", "1.4", "1.0"];

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsAudioState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth)
    {
        SetCategory(Audio);

        var musicTitle = new Text(114, 9, 94, 8);
        MusicVolume = new Slider(104, 16, 94, 18);
        // Nearer together than the reference's, which are 32 apart, to have room for the port's own.
        var soundTitle = new Text(114, 9, 94, 36);
        SoundVolume = new Slider(104, 16, 94, 46);
        var interfaceTitle = new Text(114, 9, 94, 64);
        InterfaceVolume = new Slider(104, 16, 94, 74);
        var ambienceTitle = new Text(114, 9, 94, 92);
        AmbienceVolume = new Slider(104, 16, 94, 102);

        var musicFormatTitle = new Text(114, 9, 206, 40);
        MusicFormat = new ComboBox(this, 104, 16, 206, 50);
        CurrentMusic = new Text(114, 9, 206, 68);

        var soundFormatTitle = new Text(114, 9, 206, 82);
        SoundFormat = new ComboBox(this, 104, 16, 206, 92);
        CurrentSound = new Text(114, 9, 206, 110);

        var videoFormatTitle = new Text(114, 9, 206, 8);
        VideoFormat = new ComboBox(this, 104, 16, 206, 18);

        var optionsTitle = new Text(114, 9, 94, 120);
        BackgroundMute = new ToggleTextButton(104, 16, 94, 130);

        // The port's own, where the reference's page has room.
        var soundFontTitle = new Text(114, 9, 206, 121);
        SoundFont = new ComboBox(this, 104, 16, 206, 131);

        Add(musicTitle, "text", PageCategory);
        Add(MusicVolume, "button", PageCategory);
        Add(soundTitle, "text", PageCategory);
        Add(SoundVolume, "button", PageCategory);
        Add(interfaceTitle, "text", PageCategory);
        Add(InterfaceVolume, "button", PageCategory);
        Add(ambienceTitle, "text", PageCategory);
        Add(AmbienceVolume, "button", PageCategory);
        Add(videoFormatTitle, "text", PageCategory);
        Add(musicFormatTitle, "text", PageCategory);
        Add(CurrentMusic, "text", PageCategory);
        Add(soundFormatTitle, "text", PageCategory);
        Add(CurrentSound, "text", PageCategory);
        Add(soundFontTitle, "text", PageCategory);
        // Before the lists above it, which open over it.
        Add(SoundFont, "button", PageCategory);
        Add(SoundFormat, "button", PageCategory);
        Add(MusicFormat, "button", PageCategory);
        Add(VideoFormat, "button", PageCategory);
        Add(optionsTitle, "text", PageCategory);
        Add(BackgroundMute, "button", PageCategory);

        CenterAllSurfaces();

        var draft = Application.Options.Draft;
        musicTitle.SetText(Tr("STR_MUSIC_VOLUME").Text);
        SetSlider(MusicVolume, "musicVolume", 0, MaximumVolume, "STR_MUSIC_VOLUME_DESC");
        soundTitle.SetText(Tr("STR_SFX_VOLUME").Text);
        SetSlider(SoundVolume, "soundVolume", 0, MaximumVolume, "STR_SFX_VOLUME_DESC");
        SoundVolume.OnMouseRelease(_ => Context.Audio?.PlaySoundSample(IsOnStack));
        interfaceTitle.SetText(Tr("STR_UI_VOLUME").Text);
        SetSlider(InterfaceVolume, "uiVolume", 0, MaximumVolume, "STR_UI_VOLUME_DESC");
        InterfaceVolume.OnMouseRelease(_ => Context.ButtonPressSound?.Invoke());
        ambienceTitle.SetText(OptionText("PORT_AMBIENCE_VOLUME"));
        SetSlider(AmbienceVolume, UserOptionCatalog.AmbienceVolumeId, 0, 100, "PORT_AMBIENCE_VOLUME_DESC");

        var automatic = Tr("STR_PREFERRED_FORMAT_AUTO").Text;
        musicFormatTitle.SetText(Tr("STR_PREFERRED_MUSIC_FORMAT").Text);
        SetFormat(MusicFormat, "preferredMusic", [automatic, "FLAC", "OGG", "MP3", "MOD", "WAV", "Adlib", "GM", "MIDI"], "STR_PREFERRED_MUSIC_FORMAT_DESC", reload: true);
        CurrentMusic.SetText(Tr("STR_CURRENT_FORMAT").Arg(NameOf(Context.Audio?.MusicFormat)).Text);

        soundFormatTitle.SetText(Tr("STR_PREFERRED_SFX_FORMAT").Text);
        SetFormat(SoundFormat, "preferredSound", [automatic, "1.4", "1.0"], "STR_PREFERRED_SFX_FORMAT_DESC", reload: true);
        CurrentSound.SetText(Tr("STR_CURRENT_FORMAT").Arg(SoundFormats[(int)(Context.Audio?.SoundFormat ?? RuntimeSoundFormat.Automatic)]).Text);

        videoFormatTitle.SetText(Tr("STR_PREFERRED_VIDEO_FORMAT").Text);
        SetFormat(VideoFormat, "preferredVideo", [Tr("STR_PREFERRED_VIDEO_ANIMATION").Text, Tr("STR_PREFERRED_VIDEO_SLIDESHOW").Text],
            "STR_PREFERRED_VIDEO_FORMAT_DESC", reload: false);

        soundFontTitle.SetText(OptionText("PORT_SOUND_FONT"));
        // A file that is not there, or that lies elsewhere, is listed as long as it is chosen. One name in other cases is one file where the system has it so.
        var names = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var chosen = draft.GetString(UserOptionCatalog.SoundFontId);
        if (SoundFontFile.IsSystem(chosen)) chosen = "";
        string[] fonts = ["", .. application.SoundFonts.Append(chosen).Where(static font => font.Length != 0).Distinct(names)];
        SetList(SoundFont, [OptionText(application.HasSystemInstruments ? "PORT_SOUND_FONT_SYSTEM" : "PORT_SOUND_FONT_NONE"), .. fonts.Skip(1).Select(NameOfFont)], Array.FindIndex(fonts, font => names.Equals(font, chosen)), selected =>
        {
            Application.Options.Set(UserOptionCatalog.SoundFontId, fonts[selected]);
            Application.Options.RestartNeeded = true;
        }, application.HasSystemInstruments ? "PORT_SOUND_FONT_DESC" : "PORT_SOUND_FONT_NONE_DESC");

        // They need a restart, so they are not offered over a campaign; the sound sets are UFO's only.
        var restarts = Origin == OptionsOrigin.Menu;
        foreach (var surface in new Surface[] { musicFormatTitle, MusicFormat, CurrentMusic, soundFontTitle, SoundFont }) surface.SetVisible(restarts);
        foreach (var surface in new Surface[] { soundFormatTitle, SoundFormat, CurrentSound }) surface.SetVisible(restarts && !Context.Content.HasSoundDefinitions);

        optionsTitle.SetText(Tr("STR_SOUND_OPTIONS").Text);
        SetToggle(BackgroundMute, "STR_BACKGROUND_MUTE", "backgroundMute");

        void SetFormat(ComboBox list, string id, IReadOnlyList<string> formats, string tooltip, bool reload) =>
            SetList(list, formats, draft.GetInt(id), selected =>
            {
                Set(id, selected);
                if (reload) Application.Options.RestartNeeded = true;
            }, tooltip);
    }

    public Slider MusicVolume { get; }

    public Slider SoundVolume { get; }

    public Slider InterfaceVolume { get; }

    public Slider AmbienceVolume { get; }

    public ComboBox MusicFormat { get; }

    public Text CurrentMusic { get; }

    public ComboBox SoundFont { get; }

    public ComboBox SoundFormat { get; }

    public Text CurrentSound { get; }

    public ComboBox VideoFormat { get; }

    public ToggleTextButton BackgroundMute { get; }
}
