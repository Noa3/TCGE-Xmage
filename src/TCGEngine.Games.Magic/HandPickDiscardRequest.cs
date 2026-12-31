// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The caster's choice from a revealed hand, bound to the resolving spell, target and current hand.</summary>
internal static class HandPickDiscardRequest
{
    internal const string Prefix = "magic.hand-pick-discard:";

    public static string KeyFor(AbilityResolution resolution) => Prefix + resolution.Id.Value;
    public static bool IsPick(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static bool IsProgram(ICardAbility? ability) => ability is { Effects: [HandPickDiscardEffect effect, ..], Targets: [PlayerTargetSpec spec] }
        && spec.OpponentsOnly == effect.OpponentsOnly;

    internal static string CardPhrase(HandPickFilter filter) => filter switch
    {
        HandPickFilter.Any => "a card",
        HandPickFilter.NoncreatureNonland => "a noncreature, nonland card",
        HandPickFilter.Nonland => "a nonland card",
        HandPickFilter.NonlandManaValueAtMostThree => "a nonland card with mana value 3 or less",
        HandPickFilter.CreatureOrPlaneswalker => "a creature or planeswalker card",
        HandPickFilter.Creature => "a creature card",
        HandPickFilter.Artifact => "an artifact card",
        HandPickFilter.ArtifactOrCreature => "an artifact or creature card",
        HandPickFilter.InstantOrSorcery => "an instant or sorcery card",
        HandPickFilter.Noncreature => "a noncreature card",
        HandPickFilter.Enchantment => "an enchantment card",
        HandPickFilter.NonlandPermanent => "a nonland permanent card",
        HandPickFilter.CreatureEnchantmentOrPlaneswalker => "a creature, enchantment, or planeswalker card",
        HandPickFilter.NonbasicLand => "a nonbasic land card",
        HandPickFilter.NonlegendaryNonland => "a nonlegendary, nonland card",
        HandPickFilter.ArtifactInstantOrSorcery => "an artifact, instant, or sorcery card",
        HandPickFilter.GreenOrWhiteCreature => "a green or white creature card",
        HandPickFilter.SpiritOrArcane => "a Spirit or Arcane card",
        HandPickFilter.ManaValueAtLeastThree => "a card with mana value 3 or greater",
        HandPickFilter.ManaValueAtLeastFour => "a card with mana value 4 or greater",
        _ => throw new InvalidOperationException("Unknown hand-pick filter."),
    };

    internal static string Prompt(PlayerId target, HandPickFilter filter) =>
        $"{target} reveals their hand. Choose {CardPhrase(filter)} to discard.";

    /// <summary>The current hand in zone order.</summary>
    internal static IReadOnlyList<CardInstanceId> HandOf(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray();

    internal static bool IsEligible(CardDefinition definition, HandPickFilter filter) => filter switch
    {
        HandPickFilter.Any => true,
        HandPickFilter.NoncreatureNonland => !definition.HasType(MagicCardTypes.Creature) && !definition.HasType(MagicCardTypes.Land),
        HandPickFilter.Nonland => !definition.HasType(MagicCardTypes.Land),
        // In a hand a card's mana value is its printed value, with X equal to zero (CR 202.3, 107.3).
        HandPickFilter.NonlandManaValueAtMostThree => !definition.HasType(MagicCardTypes.Land)
            && MagicPermanentManaValue.OfDefinition(definition) <= 3,
        HandPickFilter.CreatureOrPlaneswalker => definition.HasType(MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Planeswalker),
        HandPickFilter.Creature => definition.HasType(MagicCardTypes.Creature),
        HandPickFilter.Artifact => definition.HasType(MagicCardTypes.Artifact),
        HandPickFilter.ArtifactOrCreature => definition.HasType(MagicCardTypes.Artifact) || definition.HasType(MagicCardTypes.Creature),
        HandPickFilter.InstantOrSorcery => definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery),
        HandPickFilter.Noncreature => !definition.HasType(MagicCardTypes.Creature),
        HandPickFilter.Enchantment => definition.HasType(MagicCardTypes.Enchantment),
        HandPickFilter.NonlandPermanent => MagicCardTypes.IsPermanent(definition.Types) && !definition.HasType(MagicCardTypes.Land),
        HandPickFilter.CreatureEnchantmentOrPlaneswalker => definition.HasType(MagicCardTypes.Creature)
            || definition.HasType(MagicCardTypes.Enchantment) || definition.HasType(MagicCardTypes.Planeswalker),
        HandPickFilter.NonbasicLand => definition.HasType(MagicCardTypes.Land) && !definition.HasType("Basic"),
        HandPickFilter.NonlegendaryNonland => !definition.HasType(MagicCardTypes.Land) && !definition.HasType("Legendary"),
        HandPickFilter.ArtifactInstantOrSorcery => definition.HasType(MagicCardTypes.Artifact)
            || definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery),
        HandPickFilter.GreenOrWhiteCreature => definition.HasType(MagicCardTypes.Creature)
            && (definition.ManaColors.Contains("Green", StringComparer.OrdinalIgnoreCase)
                || definition.ManaColors.Contains("White", StringComparer.OrdinalIgnoreCase)),
        HandPickFilter.SpiritOrArcane => CountSubtypePermanents.HasSubtype(definition, "Spirit") || definition.HasType("Arcane"),
        HandPickFilter.ManaValueAtLeastThree => MagicPermanentManaValue.OfDefinition(definition) >= 3,
        HandPickFilter.ManaValueAtLeastFour => MagicPermanentManaValue.OfDefinition(definition) >= 4,
        _ => false,
    };

    internal static DecisionOption[] OptionsFor(IEnumerable<(CardInstanceId Id, CardDefinition Definition)> hand, HandPickFilter filter) =>
        hand.Where(card => IsEligible(card.Definition, filter))
            .Select(card => new DecisionOption(card.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), card.Definition.Name, card.Id))
            .ToArray();

    internal static DecisionOption[] OptionsFor(MatchState state, PlayerId target, HandPickFilter filter) =>
        OptionsFor(HandOf(state, target).Select(id => (id, state.Cards.GetDefinition(id))), filter);

    /// <summary>The resolving spell that owns this question, or null when anything about it is stale.</summary>
    public static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.Spell, Countered: false }
            && entry.Controller == request.Player && request.AbilityId == KeyFor(entry.Resolution)
            && entry.Resolution.SuspendedDecision == request.Id
            && state.TryGetPlayer(request.Player, out var caster) && !caster.HasLost
            && HandPickDiscardRequest.IsProgram(entry.Resolution.Ability)
            && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0
            && entry.Resolution.PlayerTargets is [var target] && state.TryGetPlayer(target, out var victim) && !victim.HasLost
            && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } ? entry : null;
    }

    /// <summary>The exact question the live state would currently produce, or null if the saved one is stale.</summary>
    private static (StackEntry Entry, PlayerId Target, DecisionOption[] Options)? Current(MatchState state, DecisionRequest request)
    {
        if (EntryFor(state, request) is not { } entry) return null;
        var effect = (HandPickDiscardEffect)entry.Resolution.Ability.Effects[0];
        var target = entry.Resolution.PlayerTargets[0];
        var options = OptionsFor(state, target, effect.Filter);
        return options.Length >= 2 && request.Kind == DecisionKind.ChooseCard && request.MinSelections == 1 && request.MaxSelections == 1
            && !request.RequiresOrdering && request.MoveToZone is null && !request.TapOnArrival
            && request.Prompt == Prompt(target, effect.Filter) && request.Options.SequenceEqual(options)
            ? (entry, target, options) : null;
    }

    public static bool OffersCurrentCard(MatchState state, DecisionRequest request, CardInstanceId card) =>
        Current(state, request) is { } current && current.Options.Any(option => option.Card == card);

    /// <summary>The whole revealed hand is visible to the choosing player while the question is open.</summary>
    public static bool RevealsHandCard(MatchState state, DecisionRequest request, CardInstance card) =>
        Current(state, request) is { } current && card.Zone == ZoneId.Of(ZoneKind.Hand, current.Target);

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return IsPick(request) && Current(state, request) is not null && answer.SelectedOptionIds.Count == 1
            ? DecisionValidation.Ok
            : DecisionValidation.Fail("The revealed hand or resolving discard choice is no longer current.");
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        var chosen = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
        // CR 701.9a: the chosen card is discarded by its owner, not moved by the chooser.
        runtime.DiscardCardsTogether([chosen]);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
