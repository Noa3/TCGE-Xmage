// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// Which mana sources pay an open cost, and which one to use first.
/// </summary>
/// <remarks>
/// <para>
/// <b>XMage lists every mana ability, useful or not.</b> While <c>GAME_PLAY_MANA</c> asks for <c>{G}</c>, the view's
/// playable objects still hold every untapped Mountain, and naming one taps it for nothing
/// (<c>HumanPlayer.playManaAbilities</c> activates what it is given). The question says what is unpaid and an ability's
/// text says what it makes, so the sources that cannot pay are left out. When none seems to fit, all of them stay: an
/// effect may let mana be spent as though it were another colour, and XMage is the one who knows.
/// </para>
/// <para>
/// <b>The same reading pays by itself</b>, for a player who asks for it and for a host bot: the colour with the fewest
/// sources first, and for it the source that is missed least. It decides nothing XMage would not check again.
/// </para>
/// </remarks>
public static class XmagePayment
{
    /// <summary>From this price on a source costs more than its tap, and only the player spends that.</summary>
    private const int Dear = 3;

    /// <summary>What a mana ability makes: the letters it can be, and how many symbols its text names.</summary>
    private readonly record struct Output(string Letters, int Amount);

    /// <summary>The symbols still to pay, from the first line of the question: <c>Pay {2}{G}</c>.</summary>
    public static IReadOnlyList<string> Unpaid(string question)
        => Symbols(question.Split('\n', 2)[0]);

    /// <summary>The sources that can pay part of what is asked, or all of them when none says that it can.</summary>
    public static IReadOnlyList<LegalAction> Useful(string question, IReadOnlyList<LegalAction> sources)
    {
        var unpaid = Unpaid(question);
        if (unpaid.Count == 0) return sources;
        var fitting = sources.Where(source => Makes(source.Label) is var made && unpaid.Any(symbol => Pays(made, symbol))).ToList();
        return fitting.Count > 0 ? fitting : sources;
    }

    /// <summary>
    /// The source to use next for this question, or null when there is none.
    /// </summary>
    /// <param name="question">The payment question, the unpaid cost in its first line.</param>
    /// <param name="view">The payer's view: its offers are the sources, its hand says which colours are still wanted.</param>
    /// <param name="careful">Whether to stop at a source that costs more than being tapped - a sacrifice, life, a card,
    /// more mana - or whose mana is not for everything. The player who asked for an automatic payment did not agree to those.</param>
    public static LegalAction? Choose(string question, PlayerView view, bool careful)
    {
        var known = view.AllKnownCards.GroupBy(card => card.Id).ToDictionary(cards => cards.Key, cards => cards.First());
        var sources = view.LegalActions
            .Where(offer => offer.Action is ActivateAbilityAction)
            .Select(offer => (Offer: offer, Made: Makes(offer.Label), Price: Price(offer, known)))
            .Where(source => !careful || source.Price < Dear)
            .ToList();
        var unpaid = Unpaid(question);

        // A coloured symbol before the generic ones, and the one with the fewest sources before the others: whatever is
        // left over then pays the rest. A generic symbol takes anything, so it waits.
        var pool = unpaid.Where(symbol => !IsGeneric(symbol)).Distinct()
                .Select(symbol => sources.Where(source => Pays(source.Made, symbol)).ToList())
                .Where(fitting => fitting.Count > 0)
                .OrderBy(fitting => fitting.Count)
                .FirstOrDefault()
            ?? sources.Where(source => unpaid.Count == 0 || unpaid.Any(symbol => Pays(source.Made, symbol))).ToList();
        if (pool.Count == 0) return null;

        // Of those the cheapest, then the least versatile, then the colour there is most of beyond what the hand wants.
        var wanted = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Hand && zone.Zone.Owner == view.Viewer)
            .SelectMany(zone => zone.Cards)
            .Select(card => known.GetValueOrDefault(card.Id)?.PrintedManaCost ?? string.Empty)
            .SelectMany(cost => Symbols(cost).SelectMany(symbol => symbol).Distinct())
            .GroupBy(letter => letter).ToDictionary(letters => letters.Key, letters => letters.Count());
        int Spare(Output made) => made.Letters.Length == 0 ? 0
            : made.Letters.Min(letter => sources.Count(source => source.Made.Letters.Contains(letter)) - wanted.GetValueOrDefault(letter));
        return pool.OrderBy(source => source.Price)
            .ThenBy(source => source.Made.Letters.Length)
            .ThenBy(source => source.Made.Amount)
            .ThenByDescending(source => Spare(source.Made))
            .First().Offer;
    }

    /// <summary>What a source takes besides being tapped: nothing, an attacker or blocker, a wound, or something gone for good.</summary>
    private static int Price(LegalAction offer, IReadOnlyDictionary<CardInstanceId, CardView> known)
    {
        var words = offer.Label;
        var colon = words.IndexOf(':');
        var cost = colon > 0 ? words[..colon] : string.Empty;
        var effect = colon > 0 ? words[(colon + 1)..] : words;
        if (Regex.IsMatch(cost, @"\b(sacrifice|discard|exile|return|remove)\b", RegexOptions.IgnoreCase)) return Dear + 1;
        if (cost.Contains("life", StringComparison.OrdinalIgnoreCase) || Symbols(cost).Any(symbol => symbol is not ("T" or "Q")))
            return Dear;
        if (effect.Contains("Spend this mana only", StringComparison.OrdinalIgnoreCase)) return Dear;
        if (Regex.IsMatch(effect, @"damage to you|lose \d+ life|doesn't untap", RegexOptions.IgnoreCase)) return 2;
        return offer.Action is ActivateAbilityAction use && known.TryGetValue(use.Card, out var card)
            && card.Types.Any(type => type.Contains("Creature", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
    }

    /// <summary>Reads the mana out of an ability's sentence. One that names no symbol may be anything.</summary>
    private static Output Makes(string words)
    {
        var add = Regex.Match(words, @"\b[Aa]dd (?<mana>[^.]*)");
        if (!add.Success) return new Output("WUBRGC", 1);
        var sentence = add.Groups["mana"].Value;
        var symbols = Symbols(sentence).Where(symbol => symbol.Length == 1 && "WUBRGC".Contains(symbol[0])).ToList();
        if (symbols.Count > 0)
            return new Output(string.Concat(symbols.Distinct()),
                Regex.IsMatch(sentence, @"\bor\b|combination") ? 1 : symbols.Count);
        // "one mana of any color" is no colourless mana; "any type" can be.
        return new Output(sentence.Contains("color", StringComparison.OrdinalIgnoreCase)
            && !sentence.Contains("type", StringComparison.OrdinalIgnoreCase) ? "WUBRG" : "WUBRGC", 1);
    }

    private static bool Pays(Output made, string symbol)
    {
        if (IsGeneric(symbol)) return symbol != "0";
        // A hybrid takes either half; the life half of a Phyrexian symbol is no mana.
        var letters = symbol.Where(letter => "WUBRGC".Contains(letter)).ToList();
        return letters.Count == 0 || letters.Any(letter => made.Letters.Contains(letter));
    }

    /// <summary>Whether any mana pays the symbol: a number, a variable, or a hybrid with a number in it. Snow is not to be read off a source, so it counts too.</summary>
    private static bool IsGeneric(string symbol)
        => symbol.Split('/').Any(part => part is "X" or "Y" or "Z" or "S"
            || int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _));

    private static IReadOnlyList<string> Symbols(string text)
        => Regex.Matches(text, @"\{([^{}]+)\}").Select(match => match.Groups[1].Value.ToUpperInvariant()).ToList();
}
