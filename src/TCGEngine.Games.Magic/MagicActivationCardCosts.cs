// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One selected controlled creature, distinct from the legacy self-sacrifice cost.</summary>
internal sealed record SacrificeCreatureActivationCost(bool AnotherCreature = false) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => AnotherCreature ? "sacrifice another creature" : "sacrifice a creature";
}

/// <summary>One selected permanent of a creature subtype, including a noncreature kindred permanent.</summary>
internal sealed record SacrificeSubtypeActivationCost(string Subtype) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => $"sacrifice a {Subtype}";
}

// Desert is a land subtype, not a creature subtype covered by changeling.
internal sealed record SacrificeDesertActivationCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "sacrifice a Desert";
}

internal sealed record SacrificeArtifactActivationCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "sacrifice an artifact";
}

internal sealed record SacrificeLandActivationCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "sacrifice a land";
}

/// <summary>"Discard your hand" as an activation cost (CR 118.11): every card in the payer's hand is discarded,
/// chosen by the rule itself rather than by the player; an empty hand can pay it.</summary>
internal sealed record DiscardHandCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "discard your hand";
}

internal static class MagicActivationCardCosts
{
    private static bool IsVictim(MatchState state, PlayerId payer, CardInstanceId source, CardInstanceId id, ICost cost)
    {
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card || card.Controller != payer)
            return false;
        return cost switch
        {
            SacrificeCreatureActivationCost creature => (!creature.AnotherCreature || id != source)
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            // A land subtype (Forest, Mountain, ...) is a land answer, not a creature type:
            // the subtype matcher canonicalizes creature types only.
            SacrificeSubtypeActivationCost typed => MagicRules.IsCurrentLand(state, card)
                ? MagicRules.HasCurrentLandSubtype(state, card, typed.Subtype)
                : CountSubtypePermanents.MatchesSubtype(card, state.Cards.GetDefinition(id), typed.Subtype, state),
            SacrificeDesertActivationCost => MagicRules.IsCurrentLand(state, card)
                && MagicRules.HasCurrentLandSubtype(state, card, "Desert"),
            SacrificeLandActivationCost => MagicRules.IsCurrentLand(state, card),
            SacrificeArtifactActivationCost => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact),
            _ => false,
        };
    }

    private static ICost? SelectedSacrifice(ActivatedAbility ability) =>
        ability.Costs.FirstOrDefault(cost => cost is SacrificeCreatureActivationCost or SacrificeSubtypeActivationCost
            or SacrificeDesertActivationCost or SacrificeLandActivationCost or SacrificeArtifactActivationCost
            or SelectedCardsCost { Mode: SelectedCardsMode.Sacrifice });

    /// <summary>
    /// An activation the shared reader produced from its printed cost block and body. Its one selected sacrifice or discard is
    /// paid through the same selection, validation and restore checks as the dedicated recipes.
    /// </summary>
    internal static bool IsGenericReadActivation(CardDefinition source, ActivatedAbility ability) =>
        (ability.Id == source.Id + ":ability" || ability.Id.StartsWith(source.Id + ":ability#", StringComparison.Ordinal)
            // A station threshold line (":ability:station12") and a land's own "<costs>: Draw a card." (":draw") are read from the same
            // printed cost block and body.
            || ability.Id.StartsWith(source.Id + ":ability:station", StringComparison.Ordinal)
            || ability.Id == source.Id + ":draw" && ability.Effects is [DrawCardsEffect]
            || ability.Id == source.Id + ":graveyard" && GraveyardActivations.IsGraveyardAbility(ability))
        && ability.Text.Contains(':');

    internal static bool SelectsSacrifice(ActivatedAbility ability) => SelectedSacrifice(ability) is not null;

    private static bool SupportsSelected(CardDefinition source, ActivatedAbility ability) =>
        ScavengerGroundsRecipe.SupportsSelected(source, ability)
        || CreatureSacrificeLandRecipe.SupportsSelected(source, ability) || CreatureSacrificeAltarRecipe.SupportsSelected(source, ability)
        || CreatureSacrificeCreatureRecipe.SupportsSelected(source, ability) || CreatureSacrificePumpRecipe.SupportsSelected(source, ability)
        || CreatureSacrificeCounterRecipe.SupportsSelected(source, ability)
        || VampiricRitesRecipe.SupportsSelected(source, ability) || GoblinBombardmentRecipe.SupportsSelected(source, ability)
        || AttritionRecipe.SupportsSelected(source, ability) || StrongholdAssassinRecipe.SupportsSelected(source, ability)
        || GoblinSacrificePumpRecipe.SupportsSelected(source, ability) || SkirkProspectorRecipe.SupportsSelected(source, ability)
        || SacrificeSubtypeMana.SupportsSelected(source, ability)
        || PublicLandAndGraveyardActivationRecipe.IsExcavation(ability) && PublicLandAndGraveyardActivationRecipe.Supports(source, ability)
        || IsGenericReadActivation(source, ability);

    internal static string? Error(MatchState state, PlayerId payer, CardInstanceId source, ActivatedAbility ability,
        IReadOnlyList<CardInstanceId>? chosen)
    {
        if (ability.Costs.OfType<CrewCost>().FirstOrDefault() is { } crew)
            return Crew.Error(state, payer, source, crew, chosen);
        if (ability.Costs.OfType<StationCost>().Any())
            return Station.Error(state, payer, source, chosen);
        if (ability.Costs.OfType<SelectedCardsCost>().FirstOrDefault() is { } selected)
            return ability.Costs.Count(cost => cost is SelectedCardsCost or SacrificeCreatureActivationCost or SacrificeSubtypeActivationCost
                    or SacrificeDesertActivationCost or SacrificeLandActivationCost or SacrificeArtifactActivationCost or DiscardCost) > 1
                ? "Only one selected-card cost is supported per activation." : selected.Error(state, payer, source, chosen);
        if (ability.Costs.Any(cost => cost is DiscardSelfCost))
        {
            if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Hand } card || card.Owner != payer || card.Controller != payer
                || chosen is not { Count: 0 }
                || !CyclingRecipe.Supports(state.Cards.GetDefinition(source), ability) && !GraveyardActivations.IsHandAbility(ability))
                return "Cycling requires its card in your hand and no selected cards.";
            return null;
        }
        if (ability.Costs.Any(cost => cost is ExileSelfFromGraveyardCost))
            return state.Cards.TryGet(source) is { } exiled && exiled.Zone == ZoneId.Of(ZoneKind.Graveyard, payer) && exiled.Owner == payer
                && chosen is { Count: 0 } && GraveyardActivations.IsGraveyardAbility(ability)
                ? null : "This cost exiles its own card from your graveyard and selects nothing else.";
        if (ability.Costs.Any(cost => cost is ExileSourceActivationCost))
        {
            if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } card || card.Controller != payer
                || chosen is not { Count: 0 }) return "This cost requires its battlefield source and no selected cards.";
            var definition = state.Cards.GetDefinition(source);
            if (!(IsGenericReadActivation(definition, ability) || RelicOfProgenitusRecipe.SupportsSweep(definition, ability)
                || CrookOfCondemnationRecipe.SupportsSweep(definition, ability)
                || !card.IsTapped && (SentinelTotemRecipe.SupportsSweep(definition, ability)
                    || LanternOfTheLostRecipe.SupportsSweep(definition, ability))))
                return "This permanent cannot pay the printed self-exile cost.";
        }
        if (ability.Costs.Any(cost => cost is DiscardHandCost))
        {
            if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } sourceCard || sourceCard.Controller != payer
                || chosen is not { Count: 0 }
                || ability.Costs.Any(cost => cost is DiscardCost or DiscardSelfCost or RandomDiscardCost or SelectedCardsCost)
                || !IsGenericReadActivation(state.Cards.GetDefinition(source), ability))
                return "Discarding your hand requires its battlefield source and selects no other cards.";
            return null;
        }
        if (SelectedSacrifice(ability) is not { } cost) return MagicDiscardCosts.Error(state, payer, source, ability, chosen);
        if (!SupportsSelected(state.Cards.GetDefinition(source), ability))
            return "This complete selected sacrifice activation is not supported.";
        if (chosen is [var victim] && IsVictim(state, payer, source, victim, cost)) return null;
        if (cost is SacrificeCreatureActivationCost { AnotherCreature: true })
            return "Choose another creature you control on the battlefield to sacrifice as a cost.";
        var subject = cost switch
        {
            SacrificeSubtypeActivationCost typed => typed.Subtype,
            SacrificeDesertActivationCost => "Desert",
            SacrificeLandActivationCost => "land",
            SacrificeArtifactActivationCost => "artifact",
            _ => "creature",
        };
        return $"Choose exactly one {subject} you control on the battlefield to sacrifice as a cost.";
    }

    internal static IEnumerable<ActivateAbilityAction> Choices(MatchState state, ActivatedAbility ability, ActivateAbilityAction action)
    {
        if (ability.Costs.OfType<CrewCost>().FirstOrDefault() is { } crew)
        {
            foreach (var members in Crew.Crews(state, action.Player, action.Card, crew)) yield return action with { ChosenCostCards = members };
            yield break;
        }
        if (ability.Costs.OfType<StationCost>().Any())
        {
            foreach (var tapped in Station.Choices(state, action.Player, action.Card)) yield return action with { ChosenCostCards = tapped };
            yield break;
        }
        if (ability.Costs.OfType<SelectedCardsCost>().FirstOrDefault() is { } selected)
        {
            foreach (var cards in selected.Choices(state, action.Player, action.Card)) yield return action with { ChosenCostCards = cards };
            yield break;
        }
        if (SelectedSacrifice(ability) is not { } cost)
        {
            foreach (var choice in MagicDiscardCosts.Choices(state, ability, action)) yield return choice;
            yield break;
        }
        if (!SupportsSelected(state.Cards.GetDefinition(action.Card), ability)) yield break;
        foreach (var card in state.Battlefields)
            if (IsVictim(state, action.Player, action.Card, card.Id, cost)) yield return action with { ChosenCostCards = [card.Id] };
    }
}
