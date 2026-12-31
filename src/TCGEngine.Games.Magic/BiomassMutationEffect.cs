// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures you control become X/X until end of turn." (Biomass Mutation): each
/// creature the controller controls at resolution gets a turn-bound stamp setting
/// its base power and toughness to the announced X (layer 7b, after printed base
/// and self-animation; counters and additive modifiers still apply on top).
/// </summary>
internal sealed class BecomeCreaturesXXEffect(int? fixedAmount = null) : EffectComponent
{
    internal const string Kind = "magic.become-xx-until-eot";

    internal int? FixedAmount { get; } = fixedAmount;

    public override string Id => FixedAmount is { } n ? $"become-xx:fixed:{n}" : "become-xx:creatures-you-control";
    public override string Describe() => FixedAmount is { } n
        ? $"creatures you control become {n}/{n} until end of turn"
        : "creatures you control become X/X until end of turn";

    public override void Resolve(EffectContext context)
    {
        var x = FixedAmount ?? new AnnouncedXValue().Amount(context.State, context.Resolution);
        var stamped = 0;
        foreach (var card in context.State.Battlefields
                     .Where(card => card.Controller == context.Controller
                         && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)).ToArray())
        {
            card.TurnBound.Add(new TurnBoundEffect(Kind, x.ToString(CultureInfo.InvariantCulture), context.State.TurnNumber));
            stamped++;
        }
        context.Log(FormattableString.Invariant($"{stamped} creature(s) become {x}/{x} until end of turn."));
    }

    /// <summary>The base power and toughness this stamp sets on the card this turn, if any.</summary>
    internal static int? Of(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield) return null;
        for (var i = card.TurnBound.Count - 1; i >= 0; i--)
        {
            var effect = card.TurnBound[i];
            if (effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber
                && int.TryParse(effect.Keyword, NumberStyles.None, CultureInfo.InvariantCulture, out var x))
                return x;
        }
        return null;
    }
}
