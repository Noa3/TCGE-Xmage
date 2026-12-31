// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile up to two target cards from that player's graveyard." (Skullsnatcher, on its own
/// combat damage to a player): the controller picks up to two cards in the damaged player's
/// graveyard (the event player, recorded by CollectPlayerDamageTriggers) and exiles them.</summary>
internal sealed class ExileUpToTwoFromEventPlayerGraveyardEffect : ResolutionChoiceEffect, IEventPlayerEffect
{
    public override string Id => "exile-up-to-two-from-event-player-graveyard";
    public override string Describe() => "exile up to two target cards from that player's graveyard";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Exile up to two target cards from that player's graveyard.";
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(2, options);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (resolution.EventController is not { Player.IsValid: true } witness
            || !state.TryGetPlayer(witness.Player, out var damaged) || damaged.HasLost)
            return [];
        return
        [
            .. state.Zone(ZoneId.Of(ZoneKind.Graveyard, witness.Player)).Order
                .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        foreach (var option in selected)
        {
            if (state.Cards.TryGet(CardOf(option)) is { Zone.Kind: ZoneKind.Graveyard } card)
            {
                runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
                runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} is exiled.");
            }
        }
    }
}
