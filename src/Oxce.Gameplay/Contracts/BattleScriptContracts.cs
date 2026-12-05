using Oxce.Gameplay.Campaigns;

namespace Oxce.Gameplay.Contracts;

/// <summary>
/// A battle script flashed a message (<c>BattleGame.flashMessage</c> and <c>flashLongMessage</c>, <c>BattlescapeState::warningRaw</c> and <c>warningLongRaw</c>): the
/// <paramref name="Message"/> is the script's text, a string key the client translates, and <paramref name="Arguments"/> fill its <c>{0}</c>, <c>{1}</c> slots in order
/// (at most four). The reference shows it on the one screen it has, X-COM's, so it reaches the viewers of X-COM's side only (ADR 0045).
/// </summary>
public sealed record BattleMessageFlashed(string Message, IReadOnlyList<int> Arguments, bool LongMessage) : ICampaignEvent;
