// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Chord of Calling ("Convoke$Search your library for a creature card with converted mana cost X or less and put it onto the
/// battlefield. Then shuffle your library."): an announced-X instant whose cost convoke may pay (Convoke, CR 702.51); the
/// search may find nothing (CR 701.23b), the library is shuffled either way. Only that whole printed text is read, in both
/// of its catalogue spacings.
/// </summary>
internal static class ChordSearch
{
    private static readonly string[] Programs =
    [
        "Search your library for a creature card with converted mana cost X or less and put it onto the battlefield. Then shuffle your library.",
        "Search your library for a creature card with converted mana cost X or less and put it onto the battlefield.  Then shuffle your library.",
    ];

    internal static bool Matches(CardDefinition definition)
    {
        if (definition.PrintedManaCost?.Split("{X}").Length != 2 || !definition.HasType(MagicCardTypes.Instant) || definition.Types.Count != 1)
            return false;
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).ToArray();
        // The spell reader sees the program with its keyword field split off (SpellFieldsOnly); the cast still reads Convoke
        // from the printed definition.
        return fields is [var keyword, var program] && Convoke.IsLine(keyword) && Convoke.KindOf(definition) == Convoke.Kind.Convoke
                && Programs.Contains(program, StringComparer.Ordinal)
            || fields is [var only] && Programs.Contains(only, StringComparer.Ordinal);
    }
}

/// <summary>One creature card with mana value X or less from the library onto the battlefield (or none), then a shuffle.</summary>
internal sealed class ChordSearchEffect : ResolutionChoiceEffect
{
    public override string Id => "search-creature-mana-value-x-to-battlefield";
    public override string Describe() => "search your library for a creature card with mana value X or less, put it onto the battlefield, then shuffle";
    internal override bool LooksAtLibrary => true;
    internal override int MinSelections(int options) => 0;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a creature card with mana value X or less from your library to put onto the battlefield.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var x = XManaValueSpells.X(resolution);
        return state.Zone(ZoneId.Of(ZoneKind.Library, chooser)).Order
            .Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature) && XManaValueSpells.ManaValue(state, id) <= x)
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture), state.Cards.GetDefinition(id).Name, id))
            .ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 1 && state.Cards.TryGet(CardOf(selected[0])) is { } card && card.Zone == ZoneId.Of(ZoneKind.Library, controller))
        {
            card.Controller = controller;
            runtime.MoveCard(card.Id, ZoneId.Battlefield);
            runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} is put onto the battlefield.");
        }
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
    }

    internal override void NoOptions(EffectContext context)
    {
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, context.Controller));
        context.Log("No creature card with mana value X or less was found.");
    }
}
