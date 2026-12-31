// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string DivisionAbility = "magic.cast.divided-damage";

    private ActionResult ValidateDividedTargets(MatchState state, DividedDamageTargetSpec spec,
        IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack, PlayerId chooser, IReadOnlyList<PlayerId> players)
    {
        var count = cards.Count + players.Count;
        if (stack.Count != 0 || count is not (1 or 2) || cards.Distinct().Count() != cards.Count
            || players.Distinct().Count() != players.Count)
            return ActionResult.Rejected("Choose one or two distinct damage recipients.");
        if (cards.Any(id => !spec.IsLegalPermanentTarget(state, id, chooser)
            || !CanTargetByShroudAndHexproof(state, chooser, id, Teams)))
            return ActionResult.Rejected("A selected permanent is not a legal damage target.");
        var legalPlayers = spec.GetLegalPlayerTargets(state, chooser);
        return players.All(legalPlayers.Contains) ? ActionResult.AcceptedResult
            : ActionResult.Rejected("A selected player is not a legal damage target.");
    }

    private static DecisionOption DivisionOption(AbilityResolution resolution)
    {
        var count = resolution.Targets.Count + resolution.PlayerTargets.Count;
        var amount = count is 1 or 2 ? 2 / count : 0;
        var recipients = resolution.Targets.Select(id => FormattableString.Invariant($"card:{id.Value}={amount}"))
            .Concat(resolution.PlayerTargets.Select(id => FormattableString.Invariant($"player:{id.Value}={amount}"))).ToArray();
        return new DecisionOption(string.Join(";", recipients),
            $"Announce {amount} damage to each of {count} selected target(s)", Amount: 2);
    }

    private void BeginDivision(MatchState state, StackEntry entry, CardInstance card,
        MagicMana.ManaCost cost, ZoneId origin, IEffectRuntime runtime)
    {
        var question = runtime.NewDecisionId();
        _unpaidSpells.Add(question, new UnpaidSpellCost(entry.Controller, card.Id, entry.Id, cost, origin));
        MarkSpellPaymentOrigin(state, _unpaidSpells[question]);
        // CR 601.2d precedes mana payment. With total two and positive shares, each selected
        // recipient count has exactly one allocation; do not invent an illegal zero-share option.
        runtime.CreateDecision(new DecisionRequest(question, entry.Controller, DecisionKind.AssignDamage,
            "Announce the division of 2 damage before payment", new[] { DivisionOption(entry.Resolution) },
            abilityId: DivisionAbility));
    }

    private ActionResult ValidateDivisionAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (request.AbilityId != DivisionAbility || state.PendingPayments.ContainsKey(request.Id)
            || !_unpaidSpells.TryGetValue(request.Id, out var pending))
            return ActionResult.Rejected("This division is no longer pending.");
        var entry = state.Stack.FirstOrDefault(item => item.Id == pending.Entry);
        if (entry is null || entry.Countered || entry.Kind != StackItemKind.Spell
            || entry.SourceCard != pending.Card || entry.Controller != pending.Payer || request.Player != pending.Payer
            || state.Cards.TryGet(pending.Card) is not { Zone.Kind: ZoneKind.Stack }
            || entry.Resolution.Ability.Targets is not [DividedDamageTargetSpec]
            || request.Kind != DecisionKind.AssignDamage || request.MinSelections != 1 || request.MaxSelections != 1
            || !request.Options.SequenceEqual(new[] { DivisionOption(entry.Resolution) })
            || answer.SelectedOptionIds.Count != 1 || answer.SelectedOptionIds[0] != DivisionOption(entry.Resolution).Id
            || SpellManaError(state, pending.Payer, pending.Cost) is not null)
            return ActionResult.Rejected("The division is not bound to this unpaid spell and its declared recipients.");
        return ActionResult.AcceptedResult;
    }

    private bool ApplyDivision(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        if (request.AbilityId != DivisionAbility) return false;
        var validation = ValidateDivisionAnswer(state, request, answer);
        if (!validation.Accepted) return false;
        var pending = _unpaidSpells[request.Id];
        var entry = state.Stack.Single(item => item.Id == pending.Entry);
        _unpaidSpells.Remove(request.Id);
        UnmarkSpellPaymentOrigin(state, pending.Card);
        if (pending.Cost.TotalRequired > 0)
            BeginSpellPayment(state, entry, state.Cards.GetDefinition(pending.Card), state.Cards.Get(pending.Card),
                pending.Payer, pending.Cost, pending.Origin, runtime);
        else CompleteSpellCast(state, pending.Payer, pending.Card, pending.Origin, runtime);
        return true;
    }

    private void ResolveDividedDamage(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        var original = entry.Resolution;
        var spec = (DividedDamageTargetSpec)original.Ability.Targets[0];
        _auraTargetLocks.TryGetValue(original.Id, out var locks);
        var cards = original.Targets.Select((id, slot) =>
            locks is not null && slot < locks.Length && locks[slot] == IncarnationOf(id)
                && spec.IsLegalPermanentTarget(state, id, entry.Controller)
                && CanTargetByShroudAndHexproof(state, entry.Controller, id, Teams)
                && !HasColorProtectedSpellTarget(state, SpellCardOf(entry), new[] { id }) ? id : default).ToArray();
        var legalPlayers = spec.GetLegalPlayerTargets(state, entry.Controller);
        if (!cards.Any(id => id.IsValid) && !original.PlayerTargets.Any(legalPlayers.Contains))
        {
            // CR 608.2b: no effect or successful-resolution event exists when every target is illegal.
            ForgetAuraTargetLock(original.Id);
            runtime.Log("The targeted stack item has no legal targets and does not resolve (CR 608.2b).");
            if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } card)
                runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
            return;
        }
        // A transient filtered context preserves declared slots and never rewrites the announced
        // stack/replay targets. Invalid slots consume their original share but receive no damage.
        var resolution = new AbilityResolution(original.Id, original.Ability, original.Source, original.Controller,
            cards, original.ChosenModes, original.StackTargets, original.PlayerTargets);
        ExecuteResolutionEffects(original.Ability.Effects, new EffectContext(state, entry.Controller, resolution, runtime), entry);
    }
}
