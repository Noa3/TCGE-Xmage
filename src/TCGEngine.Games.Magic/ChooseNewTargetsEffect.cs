// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may choose new targets for target spell or ability." / "Change the target of target spell with a single target."
/// (CR 115.7): asked while this spell resolves. The targeted stack item must have exactly one target; the options are the other
/// targets legal for it in the same channel (a permanent or card for a card target, a player for a player target, another stack
/// item for a stack target), judged with its controller as the chooser, plus keeping the target unless it must change.
/// </summary>
internal sealed class ChooseNewTargetsEffect(bool mustChange) : ResolutionChoiceEffect
{
    private const string Keep = "keep";
    internal bool MustChange { get; } = mustChange;

    public override string Id => MustChange ? "change-target" : "choose-new-targets";
    public override string Describe() => MustChange
        ? "change the target of target spell with a single target"
        : "you may choose new targets for target spell or ability";

    internal override bool AutoSingle => true;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        MustChange ? "Choose the new target." : "Choose a new target, or keep the current one.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    /// <summary>Whether the stack item has exactly one target, the shape "with a single target" names.</summary>
    internal static bool HasSingleTarget(StackEntry entry) =>
        entry.Resolution.Targets.Count + entry.Resolution.StackTargets.Count + entry.Resolution.PlayerTargets.Count == 1;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (resolution.StackTargets is not [var item] || state.Stack.FirstOrDefault(entry => entry.Id == item) is not { Countered: false } entry
            || !HasSingleTarget(entry) || entry.Resolution.Ability.Targets is not [var spec]) return [];
        var key = item.Value.ToString(CultureInfo.InvariantCulture);
        var options = new List<DecisionOption>();
        if (!MustChange) options.Add(new DecisionOption(Keep, "Keep the current target"));
        var owner = entry.Controller;
        if (entry.Resolution.Targets is [var card] && spec is not PlayerTargetSpec and not StackTargetSpec)
        {
            foreach (var other in spec.GetLegalTargets(state, owner).Where(id => id != card && id != entry.SourceCard).Distinct().OrderBy(id => id.Value))
                options.Add(new DecisionOption($"retarget:{key}:card:{other.Value}", MagicCardNames.Name(state, state.Cards.Get(other)), other));
            // An "any target" damage spell aimed at a permanent may be redirected to a player instead (CR 115.7d).
            if (spec is DamageTargetSpec damage)
                foreach (var other in damage.GetLegalPlayerTargets(state, owner)
                             .Where(player => !PlayerProtection.FromEverything(state, player)))
                    options.Add(new DecisionOption($"retarget:{key}:player:{other.Value}", other.ToString()));
        }
        else if (entry.Resolution.PlayerTargets is [var player] && spec is PlayerTargetSpec players)
        {
            foreach (var other in players.GetLegalPlayerTargets(state, owner).Where(id => id != player))
                options.Add(new DecisionOption($"retarget:{key}:player:{other.Value}", other.ToString()));
        }
        else if (entry.Resolution.PlayerTargets is [var damagedPlayer] && spec is DamageTargetSpec damageFromPlayer)
        {
            foreach (var other in damageFromPlayer.GetLegalPlayerTargets(state, owner).Where(id => id != damagedPlayer))
                options.Add(new DecisionOption($"retarget:{key}:player:{other.Value}", other.ToString()));
            foreach (var other in spec.GetLegalTargets(state, owner).Where(id => id != entry.SourceCard).Distinct().OrderBy(id => id.Value))
                options.Add(new DecisionOption($"retarget:{key}:card:{other.Value}", MagicCardNames.Name(state, state.Cards.Get(other)), other));
        }
        else if (entry.Resolution.StackTargets is [var stacked] && spec is StackTargetSpec items)
        {
            foreach (var other in items.GetLegalStackTargets(state, owner)
                         .Where(id => id != stacked && id != entry.Id && state.Stack.Any(s => s.Id == id && s.Resolution.Id != resolution.Id)))
                options.Add(new DecisionOption($"retarget:{key}:stack:{other.Value}",
                    state.Stack.First(s => s.Id == other).Description));
        }
        return options.Count == (MustChange ? 0 : 1) ? [] : [.. options];
    }

    internal override void NoOptions(EffectContext context) => context.Log("There is no other target to choose.");

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var parts = selected[0].Split(':');
        if (parts is not ["retarget", var item, var channel, var value]
            || !long.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out var stackId)
            || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || state.Stack.FirstOrDefault(entry => entry.Id.Value == stackId) is not { } entry) return;
        var changed = channel switch
        {
            "card" => entry.Resolution.Targets.Count > 0
                ? entry.Resolution.Retarget(0, [new CardInstanceId(id)])
                : entry.Resolution.RetargetToCard(new CardInstanceId(id)),
            "player" => entry.Resolution.PlayerTargets.Count > 0
                ? entry.Resolution.RetargetPlayer(0, new PlayerId((int)id))
                : entry.Resolution.RetargetToPlayer(new PlayerId((int)id)),
            "stack" => entry.Resolution.RetargetStack(0, [new StackItemId(id)]),
            _ => false,
        };
        if (changed) runtime.Log($"The target of '{entry.Description}' changed.");
    }
}
