// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "destroy target nonartifact creature that player controls of their choice.
/// It can't be regenerated" (The Abyss, Magus of the Abyss): at that player's
/// upkeep the step player — not the source's controller — chooses one of their
/// own nonartifact creatures, and it is destroyed without regeneration. The
/// choice is made on resolution, so this is a ResolutionChoiceEffect whose
/// chooser is the trigger's event player.
/// </summary>
internal sealed class DestroyChosenCreatureEffect : ResolutionChoiceEffect, IEventPlayerEffect
{
    public override string Id => "destroy-chosen-creature-that-player-controls";
    public override string Describe() =>
        "destroy target nonartifact creature that player controls of their choice; it can't be regenerated";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a nonartifact creature you control to destroy.";

    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.EventController is { Player.IsValid: true } witness ? witness.Player : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Battlefields
            .Where(card => card.Controller == controller
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                && !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var id]
            || !long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            return;
        var victim = new CardInstanceId(value);
        if (state.Cards.TryGet(victim) is not { Zone.Kind: ZoneKind.Battlefield } card
            || card.Controller != controller
            || !MagicRules.HasCurrentType(state, victim, MagicCardTypes.Creature)
            || MagicRules.HasCurrentType(state, victim, MagicCardTypes.Artifact))
            return;
        runtime.DestroyPermanent(victim, Describe(), allowRegeneration: false);
        runtime.Log(state.Cards.TryGet(victim) is { Zone.Kind: ZoneKind.Battlefield }
            ? "The chosen creature was not destroyed."
            : $"Destroy {state.Cards.GetDefinition(victim).Name}; it can't be regenerated.");
    }
}
