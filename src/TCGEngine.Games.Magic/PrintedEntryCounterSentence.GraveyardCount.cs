// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ enters the battlefield with a +1/+1 counter on it for each creature card in your graveyard." (CR 614.1c, 122.6): a
/// replacement effect like the fixed-number sentence, counted as the permanent enters (MagicRules.PrintedEntryCounters)
/// over the cards of the entering permanent's controller's graveyard that match the printed card kind.
/// </summary>
internal static partial class PrintedEntryCounterSentence
{
    [GeneratedRegex(@"\A(?<who>.+?) enters(?: the battlefield)? with (?<n>a|an|one|two|three) (?<kind>\+1/\+1|-1/-1) counters? on (?:it|him|her) for each (?<card>[a-z]+ )?card in your graveyard\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardCountSentence();

    internal sealed record GraveyardCount(string Type, int Per, Func<CardDefinition, bool> Kind);

    internal static GraveyardCount? GraveyardCountEntry(string name, string line)
    {
        if (GraveyardCountSentence().Match(line.Trim()) is not { Success: true } match || Number(match.Groups["n"].Value) is not { } per) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who is not ("This creature" or "This permanent" or "This artifact")
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        Func<CardDefinition, bool>? kind = match.Groups["card"].Success
            ? TopCardsPickEffect.KindMatcher(match.Groups["card"].Value.Trim())
            : _ => true;
        if (kind is null) return null;
        return new(match.Groups["kind"].Value == "+1/+1" ? MagicCounters.PlusOnePlusOne : MagicCounters.MinusOneMinusOne, per, kind);
    }

    internal static GraveyardCount? GraveyardCountEntryOf(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(line => GraveyardCountEntry(definition.Name, line)).FirstOrDefault(entry => entry is not null);

    /// <summary>The counters the entering card gets: the matching cards in its controller's graveyard (tokens are no cards).</summary>
    internal static IReadOnlyList<(string Type, int Amount)> GraveyardCountCounters(MatchState state, CardInstance card, GraveyardCount entry)
    {
        var count = state.Zone(ZoneId.Of(ZoneKind.Graveyard, card.Controller)).Order
            .Count(id => id != card.Id && state.Cards.TryGet(id) is { IsToken: false } && entry.Kind(state.Cards.GetDefinition(id)));
        return count > 0 ? [(entry.Type, entry.Per * count)] : [];
    }
}
