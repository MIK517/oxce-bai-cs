using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>Map's night vision, which fades in and out, and its brightness: how this player sees the map, which no other player sees.</summary>
public sealed partial class Map
{
    /// <summary>Map::FADE_INTERVAL: the milliseconds between two steps of the night vision's fade.</summary>
    public const int FadeInterval = 23;

    /// <summary>The modes of <c>toggleDebugVisionMode</c>: none, half the shade, and none of it.</summary>
    private const int BrightnessModes = 3;

    private readonly WidgetTimer _fadeTimer;
    private readonly Action _fade;

    /// <summary>Map's <c>_nightVisionOn</c> and <c>_debugVisionMode</c>, as the player set them.</summary>
    public BattleMapVision Vision { get; private set; }

    /// <summary>Map::persistToggles: where the player's choice is kept. The screen sets it.</summary>
    internal Action? VisionChosen { get; set; }

    /// <summary>What Map's constructor sets: the vision as it was kept, with the night vision faded out.</summary>
    internal void StartVision(BattleMapVision kept)
    {
        Vision = kept;
        (NightVisionFade, NightVisionColor) = (DarkShade, 0);
        Model.Screen = Model.Screen with { DebugVision = kept.Brightness, NightVision = false, NightVisionColor = 0 };
        _fadeTimer.Start();
        Invalidate();
    }

    /// <summary>Map::enableNightVision.</summary>
    public void EnableNightVision() => Choose(new(true, 0));

    /// <summary>Map::toggleNightVision.</summary>
    public void ToggleNightVision() => Choose(new(!Vision.NightVision, 0));

    /// <summary>Map::toggleDebugVisionMode.</summary>
    public void ToggleBrightness() => Choose(new(false, (Vision.Brightness + 1) % BrightnessModes));

    private void Choose(BattleMapVision vision)
    {
        Vision = vision;
        Model.Screen = Model.Screen with { DebugVision = vision.Brightness };
        Invalidate();
        VisionChosen?.Invoke();
    }

    /// <summary>Map::fadeShade: a shade a step towards the night vision or back to the night; the key of <c>keyNightVisionHold</c> turns the choice round while it is held.</summary>
    private void FadeShade()
    {
        if (Vision.NightVision != Context.IsHeld("keyNightVisionHold"))
        {
            var color = Context.Ui.NightVisionColor;
            if (NightVisionColor == color && NightVisionFade <= NightVisionShade) return;
            if (NightVisionFade > NightVisionShade) NightVisionFade--;
            Show(color, on: true);
        }
        else if (NightVisionColor != 0)
        {
            if (NightVisionFade < Model.GlobalShade)
            {
                NightVisionFade++;
                Invalidate();
            }
            else Show(0, on: false);
        }

        void Show(int color, bool on)
        {
            NightVisionColor = color;
            Model.Screen = Model.Screen with { NightVision = on, NightVisionColor = color };
            Invalidate();
        }
    }
}
