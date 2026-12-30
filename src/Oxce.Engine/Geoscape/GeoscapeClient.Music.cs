using Oxce.Engine.Audio;

namespace Oxce.Engine.Geoscape;

/// <summary>
/// The geoscape's music: <c>GeoscapeState::init</c>'s, each time the globe is on top again, that of a dogfight that starts, and that of the windows which have their own, with the sound that a window opens with. The client has no states, so each tick looks at what is on top now.
/// </summary>
public sealed partial class GeoscapeClient
{
    private const string GlobeMusic = "GMGEO";
    private const string InterceptionMusic = "GMINTER";

    // Whether the globe was initialised at all, and whether it was the top at the last tick.
    private bool _globeEntered;
    private bool _globeOnTop;
    private GeoscapePopup? _heardWindow;

    private void Play(string name, int number = 0) => Audio?.PlayMusic(name, number);

    private void FollowMusic()
    {
        PopupEntry? shown = PopupShown && !BasesOpen ? _popups[0] : null;
        // Of equal windows each is one of its own.
        var opened = shown is { } entry && !ReferenceEquals(entry.Popup, _heardWindow) ? entry : (PopupEntry?)null;
        // A window of the queue opens only from the globe, which is the top for a moment after the one before it.
        if (!_globeEntered || !_globeOnTop && (!Covered || opened is { Queued: true })) PlayGlobe();
        _globeEntered = true;
        _globeOnTop = !Covered;
        _heardWindow = shown?.Popup;
        if (shown is { Heard: false } window)
        {
            // State::_soundPlayed: a window that is on top again is not heard twice.
            _popups[0] = window with { Heard = true };
            Audio?.PlayOneOf(AudioService.GeoscapeSet, window.Popup.Sounds, () => _popups.Exists(entry => ReferenceEquals(entry.Popup, window.Popup)));
        }
        if (opened is { Popup.Music.Length: > 0 } heard) Play(heard.Popup.Music);
    }

    private void PlayGlobe()
    {
        if (_interceptions.Count != 0) Play(InterceptionMusic);
        // getMonthsPassed() == -1: until the first base stands.
        else Play(GlobeMusic, _worldReady || _entryBlocked is not null ? 0 : 1);
    }

    /// <summary>The state above is gone, and what is the top now is initialised again.</summary>
    private void HearAgain()
    {
        _globeOnTop = false;
        if (PopupShown && ReferenceEquals(_popups[0].Popup, _heardWindow) && _heardWindow!.Music.Length != 0) Play(_heardWindow.Music);
    }

    /// <summary>Another campaign's geoscape is a new state.</summary>
    private void ForgetMusic() => (_globeEntered, _globeOnTop, _heardWindow) = (false, false, null);
}
