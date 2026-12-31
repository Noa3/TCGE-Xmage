// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static string GraveyardReturnOfferLabel(MatchState state, CardDefinition spell, IReadOnlyList<CardInstanceId> targets)
    {
        if (targets.Count == 0) return $"Play {spell.Name} (no targets)";
        // These are public graveyard cards; identity also disambiguates two copies of one card.
        var choices = targets.Select(id => FormattableString.Invariant($"{state.Cards.GetDefinition(id).Name} (#{id.Value})"));
        return $"Play {spell.Name}: {string.Join(" + ", choices)}";
    }

    private static IEnumerable<IReadOnlyList<CardInstanceId>> EnumerateUpToTwoGraveyardTargets(
        MatchState state, GraveyardHandReturnTargets spec, int budget)
    {
        // For optional targets, offer none and singletons first. Enumerate each unordered
        // pair once. Direct submissions need not fit the menu budget.
        var candidates = spec.GetLegalTargets(state, state.PriorityPlayer);
        if (spec.MinimumTargets == 0)
        {
            yield return Array.Empty<CardInstanceId>();
            budget--;
        }
        if (spec.MinimumTargets <= 1)
            for (var first = 0; first < candidates.Count && budget > 0; first++, budget--)
                yield return new[] { candidates[first] };
        if (spec.MaximumTargets < 2) yield break;
        for (var first = 0; first < candidates.Count && budget > 0; first++)
            for (var second = first + 1; second < candidates.Count && budget > 0; second++, budget--)
                yield return new[] { candidates[first], candidates[second] };
    }

    private IEnumerable<CardInstanceId> LiveGraveyardReturnTargets(MatchState state, StackEntry entry)
    {
        var resolution = entry.Resolution;
        var spec = (GraveyardHandReturnTargets)resolution.Ability.Targets[0];
        if (!_auraTargetLocks.TryGetValue(resolution.Id, out var locks) || locks.Length != resolution.Targets.Count)
            yield break;
        for (var slot = 0; slot < locks.Length; slot++)
        {
            var id = resolution.Targets[slot];
            if (locks[slot] == IncarnationOf(id) && spec.IsLegalTarget(state, entry.Controller, id))
                yield return id;
        }
    }

    private IEnumerable<CardInstanceId> GraveyardReturnRecipients(MatchState state, StackEntry entry)
    {
        var targets = LiveGraveyardReturnTargets(state, entry).ToArray();
        if (!UpToTwoGraveyardReturnRecipe.IncludesSameName(entry.Resolution.Ability) || targets.Length == 0
            || !state.TryGetZone(ZoneId.Of(ZoneKind.Graveyard, entry.Controller), out var pile)) return targets;
        return SameNameGraveyardReturnGroup(targets, pile.Order,
            id => GraveyardHandReturnTargets.OwnedGraveyardDefinition(state, entry.Controller, id)?.Name);
    }

    private static IEnumerable<CardInstanceId> SameNameGraveyardReturnGroup(CardInstanceId[] targets,
        IEnumerable<CardInstanceId> orderedPile, Func<CardInstanceId, string?> ownedCardName)
    {
        // Collateral cards are not targets, so neither the creature restriction nor
        // the announcement's incarnation lock belongs on them.
        if (targets is not [var target] || ownedCardName(target) is not { Length: > 0 } name) return targets;
        return targets.Concat(orderedPile.Where(id => id != target && ownedCardName(id) == name));
    }

    private void ResolveUpToTwoGraveyardReturn(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        // CR 608.2b / 400.7: zero announced targets resolves normally; if there were targets,
        // resolve only for the original objects that still qualify. No success event on fizzle.
        if (entry.Resolution.Targets.Count > 0 && !LiveGraveyardReturnTargets(state, entry).Any())
        {
            ForgetAuraTargetLock(entry.Resolution.Id);
            runtime.Log("The targeted stack item has no legal targets and does not resolve (CR 608.2b).");
            if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } spell)
                runtime.MoveCard(spell.Id, ZoneId.Of(ZoneKind.Graveyard, spell.Owner));
            return;
        }
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        if (OfferCommanderBattlefieldReplacement(context, entry))
        {
            state.PushStack(entry);
            return;
        }
        MoveGraveyardReturnRecipients(context, entry);
        CompleteGraveyardHandReturn(context, entry);
    }

    private void CompleteGraveyardHandReturn(EffectContext context, StackEntry entry)
    {
        // CR 608.2c: self-exile is an instruction of the resolving spell, not
        // an alternative destination when its resolution fails or it is countered.
        if (entry.Resolution.Ability.Effects is [UpToTwoGraveyardReturnInstruction { ExileSource: true }]
            && context.State.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } source)
            context.Runtime.MoveCard(source.Id, ZoneId.Of(ZoneKind.Exile, source.Owner));
        CompleteResolution(context.State, entry, context.Runtime);
    }

    private void MoveGraveyardReturnRecipients(EffectContext context, StackEntry entry, CardInstanceId? toCommandZone = null)
    {
        var recipients = GraveyardReturnRecipients(context.State, entry).ToArray();
        context.Runtime.ReturnGraveyardCardsTogether(entry.Controller, recipients, toCommandZone);
        foreach (var id in recipients)
            if (id == toCommandZone) context.Log($"{context.Controller} puts their commander into the command zone instead of their hand.");
            else context.Log($"Return {MagicCardNames.Name(context, context.State.Cards.Get(id))} to {context.Controller}'s hand.");
    }
}
