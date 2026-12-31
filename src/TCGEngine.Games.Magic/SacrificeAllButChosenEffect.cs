// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "That player chooses up to two creatures they control, then sacrifices the rest."
/// (Archfiend of Depravity): the event player (the opponent whose end step it is)
/// names up to two of their creatures to keep; the rest are sacrificed.
/// </summary>
internal sealed class SacrificeAllButChosenCreaturesEffect : ResolutionChoiceEffect, IEventPlayerEffect
{
    public override string Id => "sacrifice-all-but-chosen-creatures";
    public override string Describe() => "that player chooses up to two creatures they control, then sacrifices the rest";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose up to two creatures to keep.";

    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.EventController is { Player.IsValid: true } witness ? witness.Player : null;

    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => 2;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Battlefields
            .Where(card => card.Controller == controller && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var keep = selected
            .Select(id => long.TryParse(id, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value)
                ? new CardInstanceId(value) : CardInstanceId.None)
            .Where(id => id.IsValid).ToHashSet();
        var victims = state.Battlefields
            .Where(card => card.Controller == controller
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature) && !keep.Contains(card.Id))
            .ToArray();
        foreach (var victim in victims)
            Sacrifices.One(runtime, victim.Id);
        runtime.Log($"Sacrifice the rest: {victims.Length} creature(s) sacrificed.");
    }
}
