using Oxce.Engine.Widgets;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>AliensCrashState</c>: the briefing found every alien dead in the crash. OK (the button, <c>keyOk</c> or <c>keyCancel</c>) runs the debriefing (<see cref="Gameplay.Contracts.FinishBattle"/>, which for this
/// outcome runs the debriefing alone), whose screen takes this one's place.
/// </summary>
public sealed class AliensCrashState : ScreenState
{
    private const string Category = "battlescape";

    private readonly BattleUiContext _battle;

    internal AliensCrashState(BattleUiContext battle)
        : base(battle.Layer)
    {
        _battle = battle;
        Window = new Window(this, 256, 160, 32, 20);
        Ok = new TextButton(120, 18, 100, 154);
        Title = new Text(246, 80, 37, 50);

        SetStandardPalette("PAL_BATTLESCAPE");

        Add(Window, "messageWindowBorder", Category);
        Add(Ok, "messageWindowButtons", Category);
        Add(Title, "messageWindows", Category);

        CenterAllSurfaces();

        foreach (var surface in Surfaces) surface.SetHighContrast(true);
        SetWindowBackgroundImage(Window, "TAC00.SCR");

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => Finish());
        Ok.OnKeyboardPress(_ => Finish(), Context.Keys["keyOk"]);
        Ok.OnKeyboardPress(_ => Finish(), Context.Keys["keyCancel"]);

        Title.SetText(Tr("STR_ALL_ALIENS_KILLED_IN_CRASH").Text);
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetVerticalAlign(TextVerticalAlign.Middle);
        Title.SetBig();
        Title.SetWordWrap(true);
    }

    public Window Window { get; }

    public TextButton Ok { get; }

    public Text Title { get; }

    private void Finish()
    {
        // The command names no battle: once another player has finished this one, it would finish the next.
        if (BattleEnding.Next(_battle, _battle.HearOthers()) is { } followed)
        {
            _battle.Screens.Replace(followed);
            return;
        }
        if (BattleEnding.Finish(_battle, out var refusal)) return;
        // Another player's OK came first: what its finish leads to is shown here too. Any other refusal, of which the reference has none, is shown, and OK tries again.
        if (BattleEnding.Next(_battle, _battle.HearOthers()) is { } next) _battle.Screens.Replace(next);
        else _battle.Screens.Push(new InfoboxState(Context, refusal, _battle.Queries.QueryBattle()?.Depth ?? 0));
    }
}
