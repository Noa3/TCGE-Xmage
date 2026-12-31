// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts creature cards, not tokens or creatures in other zones, in the resolving player's graveyard.</summary>
public sealed record CountCreatureCardsInYourGraveyard : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, resolution.Controller))
            .Count(card => !card.IsToken && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature));

    public string Describe() => "the number of creature cards in your graveyard";
}

/// <summary>Counts currently controlled Islands, including nonbasic and additively granted subtypes.</summary>
public sealed record CountIslandsYouControl : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        MagicRules.CountCurrentControlledIslands(state, resolution.Controller);

    public string Describe() => "the number of Islands you control";
}

/// <summary>Counts cards of either spell type once in the resolving player's graveyard.</summary>
public sealed record CountInstantOrSorceryCardsInYourGraveyard : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Cards.InZone(ZoneId.Of(ZoneKind.Graveyard, resolution.Controller)).Count(card =>
        {
            if (card.IsToken) return false;
            var definition = state.Cards.GetDefinition(card.Id);
            return definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery);
        });

    public string Describe() => "the number of instant and sorcery cards in your graveyard";
}
