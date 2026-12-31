// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool ValidManipulateFateDrawSnapshot(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry saved,
        ICardAbility ability, ResolutionSerializer.PlainResolution plain, long id)
    {
        if (Commander is null || id <= 0 || id >= state.NextDecisionId || state.PendingDecisions is not [var question]
            || question.Id != id || question.Player != saved.Controller || question.OptionsJson is null
            || question.Prompt != CommanderHandReplacementPrompt || question.Kind != nameof(DecisionKind.YesNo)
            || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering
            || question.MoveToZone is not null || question.TapOnArrival || state.PendingPayments.Count != 0
            || !state.Players.Any(player => player.Id == question.Player.Value && !player.HasLost)) return false;
        var decision = new DecisionId(id);
        var resolution = new AbilityResolution(plain.Id, ability, plain.Source, plain.Controller, plain.Targets,
            plain.ChosenModes, plain.StackTargets, plain.PlayerTargets);
        resolution.SuspendForDecision(decision);
        var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description, saved.Controller, resolution, saved.Kind);
        if (JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is not { } options) return false;
        var request = new DecisionRequest(decision, question.Player, DecisionKind.YesNo, question.Prompt, options,
            question.MinSelections, question.MaxSelections, question.AbilityId);
        if (!TryReadCommanderDrawReplacement(entry, request, out var top, out var move, out var sourceOwner, out _, out _)
            || !options.SequenceEqual(CommanderDrawReplacementOptions(top))
            || !state.Cards.Any(card => card.Id == saved.SourceCard && card.Owner == sourceOwner)
            || state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(top)) != 1
            || state.ModuleCounters.GetValueOrDefault(CommanderReturnStateKey(top, "move")) != move) return false;
        var library = ZoneId.Of(ZoneKind.Library, question.Player);
        var zones = state.Zones.Where(zone => new ZoneId(zone.Kind, zone.Owner, zone.Slot) == library).Take(2).ToArray();
        return zones is [var pile] && pile.Order.FirstOrDefault() == top.Value
            && state.Zones.Sum(zone => zone.Order.Count(card => card == top.Value)) == 1
            && state.Cards.Where(card => card.Id == top.Value).Take(2).ToArray() is [{ IsToken: false } commander]
            && commander.Owner == question.Player && commander.Zone == library;
    }
}
