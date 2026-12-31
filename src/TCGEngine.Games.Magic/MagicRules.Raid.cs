// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string RaidAttackPrefix = "magic.raid.attacked:";
    private readonly HashSet<PlayerId> _raidAttackers = new();

    private static string RaidAttackKey(PlayerId player) => FormattableString.Invariant($"{RaidAttackPrefix}{player.Value}");

    private void CaptureRaidCounters(IDictionary<string, long> counters)
    {
        foreach (var player in _raidAttackers) counters.Add(RaidAttackKey(player), 1);
    }

    private void RestoreRaidCounters(IReadOnlyDictionary<string, long> counters)
    {
        _raidAttackers.Clear();
        foreach (var pair in counters)
            if (pair.Key.StartsWith(RaidAttackPrefix, StringComparison.Ordinal))
                _raidAttackers.Add(new PlayerId(int.Parse(pair.Key.AsSpan(RaidAttackPrefix.Length), CultureInfo.InvariantCulture)));
    }

    private bool TryValidateRaidSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        foreach (var (key, value) in state.ModuleCounters)
            if (key.StartsWith(RaidAttackPrefix, StringComparison.Ordinal) && (value != 1
                || !state.Players.Any(player => key == RaidAttackKey(new PlayerId(player.Id)))))
                return InvalidRaidSnapshot(out error);

        bool HasSource(long id, CardDefinition definition) => id > 0
            && (state.Cards.FirstOrDefault(card => card.Id == id) is { } source
                ? source.DefinitionId == definition.Id : state.Players.Any(player => player.HasLost));
        if (!TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var waiting, out error)) return false;
        foreach (var pending in waiting)
        {
            var raid = RaidEntryRecipe.Source(pending.Ability);
            if ((raid ?? RaidEntryRecipe.AttackLifeSource(pending.Ability)) is { } printing
                && (raid is not null && state.ModuleCounters.GetValueOrDefault(RaidAttackKey(pending.Controller)) != 1
                    || _pool.Find(printing) is not { } definition || !HasSource(pending.Source.Value, definition)
                    || !IsSupportedAutomaticTrigger(pending, definition.Id)))
                return InvalidRaidSnapshot(out error);
            if (OpponentDiscardEntryRecipe.RequiresRaid(pending.Ability)
                && state.ModuleCounters.GetValueOrDefault(RaidAttackKey(pending.Controller)) != 1)
                return InvalidRaidSnapshot(out error);
        }

        try
        {
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not TriggeredAbility ability) continue;
                if (OpponentDiscardEntryRecipe.Source(ability) is { } discardPrinting)
                {
                    var discard = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                    if (_pool.Find(discardPrinting) is not { } discardSource || !HasSource(saved.SourceCard, discardSource)
                        || !OpponentDiscardEntryRecipe.Supports(discardSource, ability) || saved.Kind != StackItemKind.TriggeredAbility
                        || OpponentDiscardEntryRecipe.RequiresRaid(ability)
                            && state.ModuleCounters.GetValueOrDefault(RaidAttackKey(saved.Controller)) != 1
                        || discard is not { Targets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0,
                            PlayerTargets: [var recipient], SuspendedDecisionId: null }
                        || discard.Id.Value != saved.Ability || discard.Source.Value != saved.SourceCard || discard.Controller != saved.Controller
                        || recipient == saved.Controller || !state.Players.Any(player => player.Id == recipient.Value)
                        || state.PendingPayments.Any(payment => payment.ResolutionId == saved.Ability)
                        || !IsValidOpponentDiscardEntryChoice(state, saved.Id, saved.Ability, recipient))
                        return InvalidRaidSnapshot(out error);
                    continue;
                }
                var raid = RaidEntryRecipe.Source(ability);
                if ((raid ?? RaidEntryRecipe.AttackLifeSource(ability)) is not { } printing)
                    continue;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var damage = RaidEntryRecipe.IsDamage(ability);
                var bounce = RaidEntryRecipe.IsBounce(ability);
                var cardTarget = RaidEntryRecipe.IsReanimation(ability) || bounce || damage && plain?.Targets is { Count: 1 };
                if (raid is not null && state.ModuleCounters.GetValueOrDefault(RaidAttackKey(saved.Controller)) != 1
                    || _pool.Find(printing) is not { } definition || !RaidEntryRecipe.Supports(definition, ability)
                    || !HasSource(saved.SourceCard, definition) || saved.Kind != StackItemKind.TriggeredAbility
                    || plain is null || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard
                    || plain.Controller != saved.Controller || plain.Targets?.Count != (cardTarget ? 1 : 0)
                    || plain.StackTargets is not { Count: 0 } || plain.PlayerTargets?.Count != (damage && !cardTarget ? 1 : 0)
                    || damage && !cardTarget && (!state.Players.Any(player => player.Id == plain.PlayerTargets![0].Value)
                        || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 0)))
                    || plain.ChosenModes is not { Count: 0 }
                    || plain.SuspendedDecisionId is not null
                        && (bounce ? state.Stack.LastOrDefault()?.Id != saved.Id : RaidEntryRecipe.DrawSource(ability) is null)
                    || state.PendingPayments.Any(payment => payment.ResolutionId == saved.Ability)
                    || cardTarget && (!plain.Targets![0].IsValid || !state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 0))
                        || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 1))))
                    return InvalidRaidSnapshot(out error);
            }
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException) { return InvalidRaidSnapshot(out error); }
        return true;
    }

    private static bool InvalidRaidSnapshot(out string? error)
    {
        error = "The Magic snapshot contains invalid Raid attack history or a mismatched Raid trigger.";
        return false;
    }
}
