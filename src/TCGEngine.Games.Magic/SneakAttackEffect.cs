// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "{R}: You may put a creature card from your hand onto the battlefield. That creature gains
/// haste. Sacrifice the creature at the beginning of the next end step." (Sneak Attack): a
/// resolution choice like Elvish Piper's, plus haste until end of turn and a next-end-step
/// sacrifice tag (the Blitz pattern in CollectStepTriggers).
/// </summary>
internal sealed class SneakPutCreatureEffect : ResolutionChoiceEffect
{
    public override string Id => "sneak-put-creature-from-hand";
    public override string Describe() =>
        "you may put a creature card from your hand onto the battlefield; it gains haste and is sacrificed at the beginning of the next end step";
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
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Hand } held && held.Controller == controller
            && state.Cards.GetDefinition(card).HasType(MagicCardTypes.Creature))
        {
            runtime.MoveCard(card, ZoneId.Battlefield);
            GrantKeywordUntilEndOfTurnEffect.TryGrant(held, MagicKeywords.Haste, state.TurnNumber);
            held.Tags.Add(SneakSacrifice.Tag);
            runtime.Log($"{controller} puts {state.Cards.GetDefinition(card).Name} onto the battlefield; it gains haste.");
        }
    }
}

/// <summary>The next-end-step sacrifice for creatures put in by Sneak Attack, collected at the
/// end step's beginning like Blitz's (CollectStepTriggers).</summary>
internal static class SneakSacrifice
{
    internal const string Tag = "magic.sneak-sacrifice";

    internal static void SacrificeDue(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Cards.All().Where(card => card.Tags.Contains(Tag) && card.Zone.Kind != ZoneKind.Battlefield))
            card.Tags.Remove(Tag);
        var due = state.Battlefields.Where(card => card.Tags.Contains(Tag)).Select(card => card.Id).ToArray();
        foreach (var id in due)
            if (state.Cards.TryGet(id) is { } card) card.Tags.Remove(Tag);
        if (due.Length > 0) Sacrifices.Together(runtime, due);
    }
}
