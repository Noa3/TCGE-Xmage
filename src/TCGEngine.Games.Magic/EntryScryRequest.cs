// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete ordered top/bottom partitions for one to three actual looked-at cards.</summary>
internal static class EntryScryRequest
{
    internal sealed record Placement(int[] Top, int[] Bottom)
    {
        internal string Id => $"top:{string.Join(',', Top)}|bottom:{string.Join(',', Bottom)}";
        internal string Label => $"Top: {(Top.Length == 0 ? "none" : string.Join(',', Top))}; bottom: {(Bottom.Length == 0 ? "none" : string.Join(',', Bottom))}.";
    }
    internal static IEnumerable<Placement> Placements(int count)
    {
        if (count is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(count));
        foreach (var permutation in Permutations(Enumerable.Range(1, count).ToArray()))
            for (var top = count; top >= 0; top--)
                yield return new Placement(permutation.Take(top).ToArray(), permutation.Skip(top).ToArray());
    }
    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }
    internal static DecisionOption[] Options(CardInstanceId[] cards) => Placements(cards.Length)
        .Select(plan => new DecisionOption(plan.Id, plan.Label, cards[plan.Top.Concat(plan.Bottom).First() - 1])).ToArray();
    internal static string PromptPrefix(int count, bool forActivation) =>
        $"Scry {count} for this {(forActivation ? "activated" : "triggered")} ability: ";
    internal static string Prompt(MatchState state, CardInstanceId[] cards, int count, bool forActivation = false) =>
        PromptPrefix(count, forActivation)
        + string.Join("; ", cards.Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"));
    internal static bool ReadsSingleActualCard(ICardAbility ability, EntryScryEffect effect) =>
        effect is { Count: 1, ForActivation: true } || SpellCastGrowthRecipe.TerminalHeroicScry(ability) is not null;
    internal static CardInstanceId[] Look(MatchState state, PlayerId player, EntryScryEffect effect, ICardAbility ability) =>
        ReadsSingleActualCard(ability, effect)
        ? ScryOneRequest.CurrentTopCard(state, player) is { } top ? [top] : []
        : state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(effect.Count).ToArray();
    internal static EntryScryEffect? Instruction(ICardAbility ability) => ability.Effects switch
    {
        [EntryScryEffect scry] => scry,
        [EntryScryEffect scry, DrawCardsEffect] when OmenEnchantmentRecipe.DrawEntrySource(ability) is not null => scry,
        _ => SpellCastGrowthRecipe.TerminalHeroicScry(ability),
    };
    internal static string KeyFor(AbilityResolution resolution) => $"magic.entry-scry:{resolution.Id.Value}";
    internal static bool IsScry(DecisionRequest request) => request.AbilityId?.StartsWith("magic.entry-scry:", StringComparison.Ordinal) == true;
    internal static bool MatchesStackKind(StackItemKind kind, ICardAbility ability) => kind switch
    {
        StackItemKind.TriggeredAbility => ability is TriggeredAbility && Instruction(ability) is { ForActivation: false },
        StackItemKind.ActivatedAbility => ActivationSourceDefinitionId(ability) is not null,
        _ => false,
    };
    internal static bool SupportsSource(CardDefinition definition, ICardAbility ability) => ability switch
    {
        TriggeredAbility trigger => SpellCastGrowthRecipe.TerminalHeroicScry(trigger) is not null
            ? SpellCastGrowthRecipe.Supports(definition, trigger)
            : EntryScryRecipe.Supports(definition, trigger) || OmenEnchantmentRecipe.SupportsDrawEntry(definition, trigger)
                || ExactScryProgram.Supports(definition, trigger) || PrintedProgram.IsOf(definition, trigger),
        ActivatedAbility => CampusLandRecipe.Supports(definition, ability) || ExactScryProgram.Supports(definition, ability)
            || CreatureSacrificeCreatureRecipe.IsScryActivation(ability) && CreatureSacrificeCreatureRecipe.SupportsSelected(definition, ability)
            || OmenEnchantmentRecipe.SupportsActivation(definition, ability) || PrintedProgram.IsOf(definition, ability),
        _ => false,
    };
    internal static string? ActivationSourceDefinitionId(ICardAbility ability) => CampusLandRecipe.IsScryActivation(ability)
        ? ability.Id[..^CampusLandRecipe.ScrySuffix.Length]
        : CreatureSacrificeCreatureRecipe.IsScryActivation(ability) ? ability.Id[..^CreatureSacrificeCreatureRecipe.Suffix.Length]
            : OmenEnchantmentRecipe.ActivationSource(ability) ?? ExactScryProgram.ActivationSource(ability);
    internal static string? SourceDefinitionId(ICardAbility ability) => (ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, Effects: [EntryScryEffect { ForActivation: false }] }
        && ability.Id.EndsWith(":event0", StringComparison.Ordinal)
            ? ability.Id[..^":event0".Length] : SpellCastGrowthRecipe.TerminalHeroicScry(ability) is not null
                ? SpellCastGrowthRecipe.TriggerSource(ability) : OmenEnchantmentRecipe.DrawEntrySource(ability) ?? ActivationSourceDefinitionId(ability)) ?? ExactScryProgram.TriggerSource(ability);

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Countered: false } && MatchesStackKind(entry.Kind, entry.Resolution.Ability)
            && entry.Controller == request.Player && entry.Resolution.Controller == request.Player
            && state.TryGetPlayer(request.Player, out var player) && !player.HasLost
            && entry.SourceCard.Value > 0 && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Id.Value > 0
            && request.AbilityId == KeyFor(entry.Resolution) && entry.Resolution.SuspendedDecision == request.Id
            && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.PlayerTargets.Count == 0
            && (state.Cards.TryGet(entry.SourceCard) is { } source
                    && SupportsSource(state.Cards.GetDefinition(source.Id), entry.Resolution.Ability)
                // A placed ability survives its source, also as another card (a copy that died); keep binding it to the
                // printed program.
                || PrintedProgram.DefinitionOf(state, entry.Resolution.Ability) is { } definition
                    && SupportsSource(definition, entry.Resolution.Ability)) ? entry : null;
    }
    private static CardInstanceId[]? CurrentLook(MatchState state, DecisionRequest request)
    {
        if (EntryFor(state, request)?.Resolution.Ability is not { } ability || Instruction(ability) is not { } effect
            || request.Kind != DecisionKind.ChooseOne || request.MinSelections != 1 || request.MaxSelections != 1
            || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival) return null;
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, request.Player));
        var cards = Look(state, request.Player, effect, ability);
        if (cards.Length == 0 || cards.Distinct().Count() != cards.Length
            || cards.Any(id => state.Cards.TryGet(id) is not { IsToken: false } card || card.Owner != request.Player || card.Zone != library.Id)
            || request.Prompt != Prompt(state, cards, effect.Count, effect.ForActivation) || !request.Options.SequenceEqual(Options(cards))) return null;
        return cards;
    }
    internal static bool OffersCurrentCard(MatchState state, DecisionRequest request, CardInstanceId card) => CurrentLook(state, request)?.Contains(card) == true;
    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return IsScry(request) && CurrentLook(state, request) is not null ? DecisionValidation.Ok
            : DecisionValidation.Fail("The resolving entry-scry choice or its looked-at cards are no longer available.");
    }
    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        var cards = CurrentLook(state, request)!;
        var plan = Placements(cards.Length).Single(plan => plan.Id == answer.SelectedOptionIds[0]);
        if (EntryFor(state, request)?.Resolution.Ability is { } ability
            && ReadsSingleActualCard(ability, Instruction(ability)!))
        {
            if (plan.Bottom.Length != 0) runtime.PutLibraryCardOnBottom(cards[0]);
        }
        else
            runtime.ReorderLibraryPrefix(request.Player, cards, plan.Top.Select(index => cards[index - 1]).ToArray(), plan.Bottom.Select(index => cards[index - 1]).ToArray());
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}

/// <summary>
/// The scry programs the strict readers produce: an activation "&lt;cost&gt;: Scry N." and a self trigger (enters, attacks, dies)
/// whose whole body is "scry N". Each is one <see cref="EntryScryEffect"/>, so the look, the question and the answer follow
/// the same path as the dedicated recipes.
/// </summary>
internal static class ExactScryProgram
{
    internal static string? ActivationSource(ICardAbility ability)
    {
        if (ability is not ActivatedAbility { Effects: [EntryScryEffect { ForActivation: true }], Targets.Count: 0, IsManaAbility: false }) return null;
        var at = ability.Id.LastIndexOf(":ability", StringComparison.Ordinal);
        return at > 0 && (ability.Id.Length == at + ":ability".Length || ability.Id[(at + ":ability".Length)..].StartsWith('#'))
            ? ability.Id[..at] : null;
    }

    internal static string? TriggerSource(ICardAbility ability)
    {
        if (ability is not TriggeredAbility { Effects: [EntryScryEffect { ForActivation: false }], Targets.Count: 0, Costs.Count: 0 }) return null;
        foreach (var marker in (string[])[":event", ":trigger"])
        {
            var at = ability.Id.LastIndexOf(marker, StringComparison.Ordinal);
            if (at > 0 && ability.Id.Length > at + marker.Length && ability.Id[(at + marker.Length)..].All(char.IsAsciiDigit))
                return ability.Id[..at];
        }
        return null;
    }

    internal static bool Supports(CardDefinition definition, ICardAbility ability) => ability switch
    {
        ActivatedAbility activation => ActivationSource(activation) == definition.Id
            && activation.Effects[0] is EntryScryEffect scry
            && ExactActivationBody.WithoutReminder(ActivationsPerTurnLimit.Split(activation.Text)?.Body ?? activation.Text)
                .EndsWith($": Scry {scry.Count}.", StringComparison.Ordinal),
        TriggeredAbility trigger => TriggerSource(trigger) == definition.Id
            && trigger.Effects[0] is EntryScryEffect scry
            && ExactActivationBody.WithoutReminder(trigger.Text).EndsWith($", scry {scry.Count}.", StringComparison.Ordinal)
            && (trigger is { Trigger: TriggerType.OnEnterBattlefield, Conditions.Count: 0 }
                || trigger is { Trigger: TriggerType.OnAttacks, Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition] }
                || trigger is { Trigger: TriggerType.OnAttacks, Conditions: [AttachedAttackerCondition] }
                || trigger is { Trigger: TriggerType.OnDestroyed, Conditions: [DiesAsItselfCondition] }
                || trigger is { Trigger: TriggerType.OnCombatDamageDealt, Conditions.Count: 0 } && OwnCombatDrawRecipe.Supports(definition, trigger)
                || trigger is { Conditions.Count: 0 } && ExactStepTrigger.Supports(definition, trigger)),
        _ => false,
    };
}
