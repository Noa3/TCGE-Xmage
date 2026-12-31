// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may put a creature card from your hand onto the battlefield." (Elvish Piper): a resolution
/// choice over the controller's creature cards in hand, with declining built in.
/// </summary>
internal sealed class PutCreatureFromHandEffect : ResolutionChoiceEffect
{
    public override string Id => "put-creature-from-hand";
    public override string Describe() => "you may put a creature card from your hand onto the battlefield";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Put a creature card from your hand onto the battlefield?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var options = state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)
                && !state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))
            .ToArray();
        return [.. options, new DecisionOption(DecisionOptions.Decline, "Do nothing")];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Hand } held && held.Controller == controller)
        {
            runtime.MoveCard(card, ZoneId.Battlefield);
            runtime.Log($"{controller} puts {state.Cards.GetDefinition(card).Name} onto the battlefield.");
        }
    }
}
