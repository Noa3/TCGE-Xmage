// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    // Far Wanderings: "Search your library for a basic land card, put that card onto the battlefield tapped, then shuffle your
    // library. Threshold — If seven or more cards are in your graveyard, instead search your library for up to three basic land
    // cards, put them onto the battlefield tapped, then shuffle your library."
    private const string FarWanderingsSearch =
        "Search your library for a basic land card, put that card onto the battlefield tapped, then shuffle your library.";
    private const string FarWanderingsThreshold =
        "If seven or more cards are in your graveyard, instead search your library for up to three basic land cards, put them onto the battlefield tapped, then shuffle your library.";

    /// <summary>
    /// The threshold sorcery that searches for one basic land, or up to three past threshold. Whether seven or more cards are in
    /// its controller's graveyard is checked as it resolves (CR 608.2h; the spell itself is still on the stack then), and that
    /// number of cards (1 or 3) picks the one search that runs: a counted program led by the count
    /// (<see cref="CountedProgramEffect"/>), so the search's questions are those of the bounded library search.
    /// </summary>
    private static ICardAbility? WithFarWanderings(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (own.Name != FarWanderingsName || own.Types is not [MagicCardTypes.Sorcery] || own.PrintedManaCost != "{2}{G}"
            || !IsFarWanderingsText(own.OracleText))
            return null;
        var one = LibrarySearchClause.Read(FarWanderingsSearch[..1].ToLowerInvariant() + FarWanderingsSearch[1..^1], forSpell: true);
        var three = LibrarySearchClause.Read("search your library for up to three basic land cards, put them onto the battlefield tapped, then shuffle your library", forSpell: true);
        if (one is not { MaximumCards: 1, ToBattlefield: true, TapOnArrival: true, OptionalSearch: false }
            || three is not { MaximumCards: 3, ToBattlefield: true, TapOnArrival: true, OptionalSearch: false }) return null;
        const string template = "Search your library for X basic land cards, put them onto the battlefield tapped, then shuffle your library.";
        var forOne = AnnouncedXSpell.TextsFor(template, 1).First();
        var forThree = AnnouncedXSpell.TextsFor(template, 3).First();
        IReadOnlyList<IEffect>? Read(string text) => text == forOne ? [one] : text == forThree ? [three] : null;
        var counted = new CountedProgramEffect(template, 1,
            static (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order.Count >= 7 ? 3 : 1, Read);
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(2, [MagicColors.Green]))], [], [counted], own.OracleText);
    }

    internal const string FarWanderingsName = "Far Wanderings";

    /// <summary>The printed text is read whole only in exactly this wording; any other stays unread (and the card refused).</summary>
    internal static OracleInterpreter.Result ReadFarWanderingsOracle(XmageCard card)
    {
        var accepted = card.ManaCost == "{2}{G}" && card.Types.SequenceEqual([MagicCardTypes.Sorcery])
            && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness) && IsFarWanderingsText(card.OracleText);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }

    private static bool IsFarWanderingsText(string oracle) =>
        oracle.Split('$').Select(NormalizedThresholdLine).ToArray() is [FarWanderingsSearch, var second]
        && second == "Threshold — " + FarWanderingsThreshold;

    private static string NormalizedThresholdLine(string line) => line.Replace("<i>", string.Empty, StringComparison.Ordinal)
        .Replace("</i>", string.Empty, StringComparison.Ordinal).Replace("&mdash;", "—", StringComparison.Ordinal)
        .Replace("Threshold - ", "Threshold — ", StringComparison.Ordinal).Trim();
}
