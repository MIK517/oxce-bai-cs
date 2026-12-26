using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>What of Map::draw hides the map while another side moves out of sight.</summary>
public sealed partial class Map
{
    private BattlescapeMessage? _message;
    private BattleAiProgress? _thinking;
    private bool _unitDying;

    /// <summary>The message over the map, made when it is first needed.</summary>
    public BattlescapeMessage Message => _message ??= new BattlescapeMessage(Context);

    /// <summary>SavedBattleGame::getHiddenMovementBackground.</summary>
    public Func<string> MessageBackground { get; set; } = static () => "TAC00.SCR";

    /// <summary>How far the host is with the turn that it thinks through, which the message hides the map for; null while it does not.</summary>
    public BattleAiProgress? Thinking
    {
        get => _thinking;
        set
        {
            if (_thinking == value) return;
            _thinking = value;
            Invalidate();
        }
    }

    /// <summary>Map::setUnitDying: a unit of the player's side turns and collapses, which is shown whoever is on turn.</summary>
    public bool UnitDying
    {
        get => _unitDying;
        set
        {
            _unitDying = value;
            Invalidate();
        }
    }

    /// <summary>
    /// Whether the message stands in the map's place: the host thinks, or in the turn that the AI plays for another side nothing of what goes on is seen, neither the unit that it is at (<c>getSelectedUnit</c>, until it is out), nor a
    /// projectile where it is now (<c>_projectileInFOV</c>), nor an impact (<c>_explosionInFOV</c>, of which the side is told those that it sees, and every blast).
    /// </summary>
    public bool IsHidden => Thinking is not null || Model.AiUnitId is not null && Model.Side != Model.Viewer.Faction && Model.AiUnit is null && !UnitDying && Projectile is not { IsSeen: true } && _explosions.Count == 0;

    private void DrawMessage(Rendering.IndexedSurface surface)
    {
        Message.Place(Width, Height, IconHeight);
        Message.Show(Thinking?.Side ?? Model.Side, Thinking?.Percent ?? Model.AiPercent, MessageBackground());
        Message.Blit(surface);
    }
}
