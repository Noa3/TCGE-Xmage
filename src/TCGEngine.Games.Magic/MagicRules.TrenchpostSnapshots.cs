// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string TrenchpostMilledCounter = "magic.trenchpost.milled";

    private bool TryValidateTrenchpostSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var marked = state.ModuleCounters.TryGetValue(TrenchpostMilledCounter, out var moved);
        var questions = state.PendingDecisions.Where(q => TargetPlayerMillRequest.IsLocusKey(q.AbilityId)).ToArray();
        var top = state.Stack.LastOrDefault();
        var found = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                if (ParseCardAbility(entry.AbilityJson) is not { Effects: [MillTargetPlayerEffect { CountsControlledLoci: true }] } mill) continue;
                var resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (!LocusLandRecipe.IsTrenchpostMill(mill) || entry.Kind != StackItemKind.ActivatedAbility
                    || resolution is null || resolution.Id.Value <= 0 || resolution.Id.Value != entry.Ability
                    || resolution.Source.Value <= 0 || resolution.Source.Value != entry.SourceCard || resolution.Controller != entry.Controller
                    || resolution.Targets is not { Count: 0 } || resolution.StackTargets is not { Count: 0 }
                    || resolution.ChosenModes is not { Count: 0 } || resolution.PlayerTargets is not [var recipient]
                    || !state.Players.Any(player => player.Id == recipient.Value)
                    || !state.Players.Any(player => player.Id == entry.Controller.Value
                        && (!player.HasLost || resolution.SuspendedDecisionId is not null))) return InvalidTrenchpost(out error);
                var definitionId = mill.Id[..^LocusLandRecipe.MillSuffix.Length];
                var source = state.Cards.SingleOrDefault(card => card.Id == entry.SourceCard);
                if (source is not null && source.DefinitionId != definitionId
                    || _pool.Find(definitionId) is not { } definition || !LocusLandRecipe.Accept(_pool, definition))
                    return InvalidTrenchpost(out error);
                if (resolution.SuspendedDecisionId is not { } suspended) continue;
                if (!ReferenceEquals(entry, top) || entry.Countered || questions is not [var q] || moved is < 2 or > int.MaxValue
                    || q.Id != suspended || q.Player != recipient || q.Kind != nameof(DecisionKind.OrderCards)
                    || !q.RequiresOrdering || q.MinSelections != moved || q.MaxSelections != moved
                    || q.AbilityId != TargetPlayerMillRequest.LocusKey(resolution.Id, (int)moved)
                    || q.Prompt != TargetPlayerMillRequest.Prompt((int)moved) || q.MoveToZone is not null || q.TapOnArrival
                    || !state.Players.Any(player => player.Id == recipient.Value && !player.HasLost)
                    || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options || options.Length != moved)
                    return InvalidTrenchpost(out error);
                var graveyard = ZoneId.Of(ZoneKind.Graveyard, recipient);
                var prefix = state.Zones.SingleOrDefault(z => z.Kind == graveyard.Kind && z.Owner == graveyard.Owner && z.Slot == graveyard.Slot)
                    ?.Order.Take((int)moved).ToHashSet();
                var group = options.Select(option => option?.Card?.Value ?? 0).ToHashSet();
                if (group.Contains(0) || group.Count != moved || prefix is null || !prefix.SetEquals(group)) return InvalidTrenchpost(out error);
                var cards = state.Cards.Where(card => group.Contains(card.Id) && card.Zone == graveyard && card.Owner == recipient && !card.IsToken)
                    .ToDictionary(card => card.Id);
                if (options.Any(option => !cards.TryGetValue(option.Card!.Value.Value, out var card)
                    || _pool.Find(card.DefinitionId) is not { } row || option != TargetPlayerMillRequest.Option(option.Card.Value, row.Name)))
                    return InvalidTrenchpost(out error);
                found = true;
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        { return InvalidTrenchpost(out error); }
        return (found || !marked && questions.Length == 0) || InvalidTrenchpost(out error);
    }

    private static bool InvalidTrenchpost(out string? error)
    {
        error = "The Magic snapshot contains an invalid Trenchpost mill ordering binding.";
        return false;
    }
}
