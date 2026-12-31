// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever an opponent is dealt combat damage by one or more creatures you control, if that
/// player lost less than N life this turn, they lose life equal to the difference."
/// (Lolth, Spider Queen's emblem): the collection is manual in the player-damage hook (the
/// threshold is checked there and again on resolution by the effect itself).
/// </summary>
internal static partial class LolthEmblemTriggers
{
    internal const string Head = "Whenever an opponent is dealt combat damage by one or more creatures you control, ";

    [GeneratedRegex(@"\AWhenever an opponent is dealt combat damage by one or more creatures you control, if that player lost less than (?<n>\d+) life this turn, they lose life equal to the difference\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Sentence().Match(text) is not { Success: true } match
            || !int.TryParse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var threshold))
            return null;
        return new TriggeredAbility(id, Head.TrimEnd(' ', ','), TriggerType.OnDealtDamageToPlayer, [], [],
            [new LoseLifeEqualToDifferenceEffect(threshold)], text,
            [new OpponentLostLessThanCondition(threshold)], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDealtDamageToPlayer, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [OpponentLostLessThanCondition condition], Effects: [LoseLifeEqualToDifferenceEffect effect] }
        && effect.Threshold == condition.Threshold
        && Sentence().Match(ability.Text) is { Success: true } match
        && int.TryParse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var threshold)
        && threshold == condition.Threshold;
}

/// <summary>"That player lost less than N life this turn" (the damaged opponent, tracked on their resources).</summary>
internal sealed class OpponentLostLessThanCondition(int threshold) : IEventAwareCondition
{
    internal int Threshold { get; } = threshold;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"that player lost less than {Threshold} life this turn";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        context.Resolution.EventController is { Player.IsValid: true } witness
        && context.State.TryGetPlayer(witness.Player, out var player)
        && player.Resources[InterveningIfGate.LifeLostTurnKey] < Threshold;
}

/// <summary>"They lose life equal to the difference": the damaged opponent loses (threshold minus
/// life already lost this turn), floored at zero so the intervening condition rechecks itself.</summary>
internal sealed class LoseLifeEqualToDifferenceEffect(int threshold) : EffectComponent, IEventPlayerEffect
{
    internal int Threshold { get; } = threshold;
    public override string Id => $"lose-life-equal-to-difference:{Threshold}";
    public override string Describe() => "they lose life equal to the difference";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is { } player
            && Threshold - ctx.State.Player(player).Resources[InterveningIfGate.LifeLostTurnKey] is var amount and > 0)
        {
            ctx.Runtime.LoseLife(player, amount);
            ctx.Log(FormattableString.Invariant($"{player} loses {amount} life."));
        }
    }
}
