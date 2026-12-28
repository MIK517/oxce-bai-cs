using System.Text;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>HitLog</c>: what this side's attacks and those on it did in X-COM's turn, a line for each weapon chosen and each reaction, and the turn's former lines (the turn diary). It is the client's (ADR 0056): made
/// from the events that the client shows, in no save, and empty after a load.
/// </summary>
/// <param name="text">The strings, with the language's line breaks.</param>
public sealed class HitLog(Func<string, string> text)
{
    private enum Entry
    {
        Other,
        Weapon,
        ReactionFire,
    }

    private readonly Func<string, string> _text = text ?? throw new ArgumentNullException(nameof(text));
    private readonly StringBuilder _line = new();
    private readonly List<string> _diary = [];
    private Entry _last;

    /// <summary>The last entry is of X-COM, as before the first.</summary>
    private bool _lastIsPlayers = true;
    private string _weapon = "";

    /// <summary>The weapon of another X-COM player whose attacks the line tells; null for any other line.</summary>
    private string? _othersWeapon;

    /// <summary>The text of the infobox (<c>getHitLogText</c>).</summary>
    public string Text => _line.ToString();

    /// <summary>The text as a row of the turn diary, on one line.</summary>
    public string Row => Text.Replace('\n', ' ');

    /// <summary>The former lines of this turn, the oldest first.</summary>
    public IReadOnlyList<string> Diary => _diary;

    /// <summary>X-COM's turn begins (<c>HITLOG_NEW_TURN</c>, <c>HITLOG_NEW_TURN_WITH_MESSAGE</c>).</summary>
    /// <param name="message">What the environment did to X-COM, or "".</param>
    public void BeginTurn(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        _diary.Clear();
        _line.Clear().Append(message.Length != 0 ? message : _text("STR_HIT_LOG_NEW_TURN"));
        _othersWeapon = null;
        Wrote(Entry.Other, isPlayers: true);
    }

    /// <summary>The player chose an action of a weapon (<c>HITLOG_PLAYER_FIRING</c>): the line of the last one stays out of the diary when nothing came of it.</summary>
    public void ChooseWeapon(string weapon)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        BeginLine(weapon, keepsLast: _last != Entry.Weapon);
        _weapon = weapon;
        Wrote(Entry.Weapon, isPlayers: true);
    }

    /// <summary>Writes what an event tells, once it is shown.</summary>
    /// <param name="raised">The event.</param>
    /// <param name="model">The battle as it is shown.</param>
    /// <remarks>An attack by a unit of another X-COM player's stands in a line of its own weapon, whose choice this client does not hear of.</remarks>
    public void Hear(ICampaignEvent raised, BattlePresentationModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        // SavedBattleGame::appendToHitLog.
        if (model.Side != BattleFaction.Player) return;
        switch (raised)
        {
            case ReactionFireBegan began:
                if (_last != Entry.ReactionFire) BeginLine(_text("STR_HIT_LOG_REACTION_FIRE"));
                Wrote(Entry.ReactionFire, IsPlayers(began.UnitId));
                break;
            // A shot of which the side sees nothing is only heard.
            case UnitFired { UnitId: < 0, Trajectory.Count: 0 }:
                break;
            case UnitFired fired:
                NewShot(fired.UnitId, fired.ItemId);
                break;
            case UnitMeleeAttacked { TerrainPart: 0 } strike:
                NewShot(strike.UnitId, strike.ItemId);
                break;
            case UnitHit { Size: { } size } hit:
                _line.Append(_text(size switch
                {
                    BattleHitSize.None => "STR_HIT_LOG_NO_DAMAGE",
                    BattleHitSize.Small => "STR_HIT_LOG_SMALL_DAMAGE",
                    _ => "STR_HIT_LOG_BIG_DAMAGE",
                }));
                Wrote(Entry.Other, IsPlayers(hit.AttackerId));
                break;
        }

        // One that is not seen is none of the player's.
        bool IsPlayers(int unit) => model.Units.TryGetValue(unit, out var known) && known.Faction == BattleFaction.Player;

        void NewShot(int unit, int item)
        {
            var isPlayers = IsPlayers(unit);
            if (isPlayers)
            {
                // X-COM shoots on after another side's line without choosing its weapon again. After another player's line the event's weapon is this player's too, which the AI or a panic may have fired.
                var fired = model.Items.GetValueOrDefault(item) is { } weapon ? _text(weapon.ItemType) : null;
                var others = model.Units[unit].ControllerSlot == model.Viewer.PlayerSlot ? null : fired ?? "";
                if (!_lastIsPlayers || others != _othersWeapon) BeginLine(others ?? (_othersWeapon is null ? _weapon : fired ?? _weapon), keepsLast: _last != Entry.Weapon);
                _othersWeapon = others;
            }
            _line.Append(_text("STR_HIT_LOG_NEW_BULLET"));
            Wrote(Entry.Other, isPlayers);
        }
    }

    private void BeginLine(string start, bool keepsLast = true)
    {
        if (keepsLast) _diary.Add(Row);
        _othersWeapon = null;
        _line.Clear().Append(start).Append("\n\n");
    }

    private void Wrote(Entry entry, bool isPlayers) => (_last, _lastIsPlayers) = (entry, isPlayers);
}
