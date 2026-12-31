// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may look at the top card of your library any time." and "You may cast creature spells from the
/// top of your library." (Ranger Class level 3; also the standing sentences on Augur of Autumn's kin):
/// permissions of a face-up permanent its controller has, gated on a Class's level when the sentence is
/// printed in a band. Looking is the inspection channel (MagicRules.CanInspectHiddenCard); casting is
/// the ordinary cast of the library's top card, offered and validated like a cast from the hand.
/// </summary>
internal static class LibraryTopPermissions
{
    internal const string LookAnyTime = "You may look at the top card of your library any time.";
    internal const string CastCreaturesFromTop = "You may cast creature spells from the top of your library.";
    internal const string CastFromTopAfterCast = "As long as you've cast a spell this turn, you may play cards from the top of your library.";
    internal const string RevealTop = "Play with the top card of your library revealed.";
    internal const string PlayTopAny = "You may play the top card of your library.";
    internal const string CastTopInstantSorcery = "You may cast the top card of your library if it's an instant or sorcery card.";
    internal const string CastTopInstantSorceryAlt = "You may cast instant and sorcery spells from the top of your library.";
    internal const string CastTopCreature = "You may cast the top card of your library if it's a creature card.";
    internal const string PlayLandsAndCastCreaturesTop = "You may play lands and cast creature spells from the top of your library.";
    internal const string CastChosenTypeFromTop = "You may cast creature spells of the chosen type from the top of your library.";

    internal static bool IsLine(string line)
    {
        var trimmed = line.Trim();
        // Garruk's Horde prints the creature line with its reminder after the period.
        return trimmed is LookAnyTime or CastCreaturesFromTop or CastFromTopAfterCast or RevealTop
            or PlayTopAny or CastTopInstantSorcery or CastTopInstantSorceryAlt or PlayLandsAndCastCreaturesTop
            or CastChosenTypeFromTop
            || trimmed.StartsWith(CastTopCreature, StringComparison.Ordinal);
    }

    // The cheap substring test first: most permanents print none of these lines, and the split below allocates.
    private static bool HasLine(CardDefinition definition, string line) =>
        definition.OracleText.Contains(line, StringComparison.Ordinal)
        && definition.OracleText.Split('$').Select(field => field.Trim()).Contains(line);

    private static bool HasLinePrefix(CardDefinition definition, string prefix) =>
        definition.OracleText.Split('$').Select(field => field.Trim()).Any(field => field.StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>"Play with the top card of your library revealed.": the top card is public knowledge
    /// for every player while a permanent its owner controls prints the line.</summary>
    internal static bool RevealsTopOf(MatchState state, PlayerId owner)
    {
        // A plain loop: this runs for every library top card in every viewer's projection (HiddenInspectionAllocationTests).
        var count = state.Cards.PermanentCount;
        for (var position = 0; position < count; position++)
        {
            var card = state.Cards.PermanentAt(position);
            if (card.Controller != owner || card.IsFaceDown) continue;
            var definition = state.Cards.GetDefinition(card.Id);
            if (HasLine(definition, RevealTop) && Holds(card, definition, RevealTop)) return true;
        }
        return false;
    }

    /// <summary>"As long as you've cast a spell this turn, you may play cards from the top of your library." (Fortune Teller's Talent level 2).</summary>
    internal static bool CanCastFromTopAfterCast(MatchState state, PlayerId player) =>
        SpellCastCounts.OfPlayer(state, player, noncreature: false, state.TurnNumber) > 0
        && state.Battlefields
            .Where(card => card.Controller == player && !card.IsFaceDown)
            .Any(card =>
            {
                var definition = state.Cards.GetDefinition(card.Id);
                return definition.OracleText.Split('$').Select(field => field.Trim()).Contains(CastFromTopAfterCast)
                    && Holds(card, definition, CastFromTopAfterCast);
            });

    /// <summary>Whether this library-top card may be played under the after-cast permission.</summary>
    internal static bool AllowsCastFromTop(MatchState state, CardInstance card, PlayerId player) =>
        card.Owner == player && card.Zone == ZoneId.Of(ZoneKind.Library, player)
        && CanCastFromTopAfterCast(state, player)
        && state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.FirstOrDefault() == card.Id;

    private static bool Holds(CardInstance source, CardDefinition definition, string line) =>
        !source.IsFaceDown
        && source.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition, line);

    internal static bool CanLook(MatchState state, PlayerId player)
    {
        var count = state.Cards.PermanentCount;
        for (var position = 0; position < count; position++)
        {
            var card = state.Cards.PermanentAt(position);
            if (card.Controller != player || card.IsFaceDown) continue;
            var definition = state.Cards.GetDefinition(card.Id);
            if ((HasLine(definition, LookAnyTime) && Holds(card, definition, LookAnyTime))
                || (HasLine(definition, RevealTop) && Holds(card, definition, RevealTop))) return true;
        }
        return false;
    }

    /// <summary>"You may play the top card of your library[ if it's an instant or sorcery / a creature
    /// card]." (Future Sight, Melek, Garruk's Horde, Benjamin Sisko): whether this top card may be
    /// played under one of those standing permissions.</summary>
    internal static bool AllowsTopPlay(MatchState state, CardInstance card, PlayerId player)
    {
        if (card.Owner != player || card.Zone != ZoneId.Of(ZoneKind.Library, player)) return false;
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, player));
        if (library.Order.Count == 0 || library.Top() != card.Id) return false;
        var topDefinition = state.Cards.GetDefinition(card.Id);
        foreach (var permanent in state.Battlefields.Where(c => c.Controller == player && !c.IsFaceDown))
        {
            var definition = state.Cards.GetDefinition(permanent.Id);
            if (HasLine(definition, PlayTopAny) && Holds(permanent, definition, PlayTopAny)) return true;
            if ((HasLine(definition, CastTopInstantSorcery) && Holds(permanent, definition, CastTopInstantSorcery)
                    || HasLine(definition, CastTopInstantSorceryAlt) && Holds(permanent, definition, CastTopInstantSorceryAlt))
                && (topDefinition.HasType(MagicCardTypes.Instant) || topDefinition.HasType(MagicCardTypes.Sorcery))) return true;
            if ((HasLinePrefix(definition, CastTopCreature) && Holds(permanent, definition, CastTopCreature)
                    || HasLine(definition, PlayLandsAndCastCreaturesTop) && Holds(permanent, definition, PlayLandsAndCastCreaturesTop))
                && topDefinition.HasType(MagicCardTypes.Creature)) return true;
            // Realmwalker's kin: only creature spells of the type this permanent chose on entry.
            if (HasLine(definition, CastChosenTypeFromTop) && Holds(permanent, definition, CastChosenTypeFromTop)
                && topDefinition.HasType(MagicCardTypes.Creature)
                && CreatureTypeChoice.Of(state, permanent.Id) is { } chosenType
                && CountSubtypePermanents.HasSubtype(topDefinition, chosenType)) return true;
        }
        return false;
    }

    internal static bool CanCastCreatures(MatchState state, PlayerId player) => state.Battlefields
        .Where(card => card.Controller == player && !card.IsFaceDown)
        .Any(card =>
        {
            var definition = state.Cards.GetDefinition(card.Id);
            return definition.OracleText.Split('$').Select(field => field.Trim()).Contains(CastCreaturesFromTop)
                && Holds(card, definition, CastCreaturesFromTop);
        });

    /// <summary>The library's top card, when it is a creature card its owner may cast from the top.</summary>
    internal static IEnumerable<CardInstanceId> Playable(MatchState state, PlayerId player)
    {
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, player));
        if (library.Order.Count == 0) yield break;
        var top = library.Top();
        if (CanCastFromTopAfterCast(state, player)) { yield return top; yield break; }
        if (AllowsTopPlay(state, state.Cards.Get(top), player)) { yield return top; yield break; }
        if (!CanCastCreatures(state, player)) yield break;
        if (state.Cards.GetDefinition(top).HasType(MagicCardTypes.Creature)) yield return top;
    }

    internal static bool AllowsCreatureCast(MatchState state, CardInstance card, PlayerId player) =>
        card.Owner == player && card.Zone == ZoneId.Of(ZoneKind.Library, player)
        && Playable(state, player).Contains(card.Id);
}
