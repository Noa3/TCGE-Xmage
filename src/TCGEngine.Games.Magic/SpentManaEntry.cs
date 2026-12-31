// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The colors of mana spent to cast a spell (CR 601.2h), recorded on the card as its cost is paid, and the entry counters
/// that read them: Sunburst (CR 702.44a: a +1/+1 counter for each color if it's a creature, otherwise a charge counter) and
/// "enters with a +1/+1 counter on it for each color of mana spent to cast it" (Converge). The record lives only from the
/// payment to the permanent's arrival; a permanent that arrives without having been cast gets no counters.
/// </summary>
internal static partial class SpentManaEntry
{
    private const string Kind = "magic.colors-spent";
    /// <summary>The colors of mana recorded as spent on this card's cast (letters), before its arrival consumes them.</summary>
    internal static string RecordedColors(CardInstance card) =>
        card.TurnBound.Where(effect => effect.Kind == Kind).Select(effect => effect.Keyword).FirstOrDefault() ?? string.Empty;

    [GeneratedRegex(@"\A(?:Sunburst(?<reminder>\s*(?:<i>)?\([^()]*\)(?:</i>)?)?|(?:This creature|(?<who>[^,.]+?)) enters(?: the battlefield)? with a (?<counter>\+1/\+1|charge) counter on it for each color of mana spent to cast it\.)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    /// <summary>The counter kind this line puts on the arriving permanent (null: Sunburst decides by type); false when unread.</summary>
    internal static bool Read(XmageCard card, string line, out string? counter)
    {
        counter = null;
        if (Line().Match(AbilityWords.Strip(line.Trim())) is not { Success: true } match) return false;
        if (match.Groups["who"].Success && match.Groups["who"].Value != card.Name) return false;
        if (match.Groups["counter"].Success) counter = match.Groups["counter"].Value == "charge" ? "charge" : MagicCounters.PlusOnePlusOne;
        return true;
    }

    internal static bool IsLine(XmageCard card, string line) => Read(card, line, out _);

    internal static void Record(MatchState state, CardInstanceId spell, MagicMana.ManaCost cost, ManaPayment payment)
    {
        if (state.Cards.TryGet(spell) is not { } card) return;
        var colors = cost.Colors.Concat(payment.Mana.Where(spent => spent.Amount > 0).Select(spent => spent.Color))
            .Where(color => AddAnyManaEffect.AllColours.Contains(color)).Distinct().OrderBy(color => color).Select(color => color.Letter());
        card.TurnBound.RemoveAll(effect => effect.Kind == Kind);
        card.TurnBound.Add(new TurnBoundEffect(Kind, string.Concat(colors), null));
        // Per-colour counts for "at least three white mana" (Adamant) and "{W}{W} was spent"
        // (Lorwyn Eclipsed's Elemental Incarnations): the distinct-colour record cannot tell 1 from 2.
        var counts = new int[5];
        foreach (var color in cost.Colors)
        {
            var index = Array.IndexOf(ColorOrder, color);
            if (index >= 0) counts[index]++;
        }
        foreach (var (color, amount) in payment.Mana)
        {
            var index = Array.IndexOf(ColorOrder, color);
            if (amount > 0 && index >= 0) counts[index] += amount;
        }
        card.TurnBound.RemoveAll(effect => effect.Kind == ColorCountsKind);
        card.TurnBound.Add(new TurnBoundEffect(ColorCountsKind, EncodeColorCounts(counts), null));
        // The total mana spent on this cast ("five or more mana was spent to cast that spell",
        // Opus): generic + colored + snow of the final cost, stamped beside the colors.
        card.TurnBound.RemoveAll(effect => effect.Kind == AmountKind);
        card.TurnBound.Add(new TurnBoundEffect(AmountKind,
            (cost.Value + cost.Colors.Count + cost.Snow).ToString(System.Globalization.CultureInfo.InvariantCulture), null));
    }

    internal const string AmountKind = "magic.mana-spent";
    private const string ColorCountsKind = "magic.color-counts";
    private const string ArrivalColorCountsKind = "magic.arrival-cast-color-counts";
    private static readonly MagicColors[] ColorOrder = [.. AddAnyManaEffect.AllColours];

    private static string EncodeColorCounts(int[] counts) =>
        string.Join(',', Enumerable.Range(0, 5).Select(index => $"{ColorOrder[index].Letter()}={counts[index]}"));

    private static int CountOf(string? encoded, char letter)
    {
        if (string.IsNullOrEmpty(encoded)) return 0;
        foreach (var part in encoded.Split(','))
            if (part.Length > 2 && part[0] == letter && part[1] == '='
                && int.TryParse(part.AsSpan(2), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var count)) return count;
        return 0;
    }

    /// <summary>
    /// A fresh cast starts a new object: previous cast facts, including those kept for entry
    /// triggers (CR 400.7), are not this cast's facts; payment stamps the new record.
    /// </summary>
    internal static void ClearBeforeCast(CardInstance card) =>
        card.TurnBound.RemoveAll(effect => effect.Kind is Kind or AmountKind or ColorCountsKind
            or ArrivalColorsKind or ArrivalRestrictionsKind or ArrivalTreasureSpentKind or ArrivalColorCountsKind);

    /// <summary>Mana of one colour spent to cast this card, as recorded at payment (0 when none).</summary>
    internal static int RecordedColorCount(CardInstance card, char letter) =>
        CountOf(card.TurnBound.Where(effect => effect.Kind == ColorCountsKind).Select(effect => effect.Keyword).FirstOrDefault(), letter);

    /// <summary>Mana of one colour spent to cast this card, preserved on its arriving permanent.</summary>
    internal static int RecordedArrivalColorCount(CardInstance card, char letter) =>
        CountOf(card.TurnBound.Where(effect => effect.Kind == ArrivalColorCountsKind).Select(effect => effect.Keyword).FirstOrDefault(), letter);

    internal static int RecordedMaxColorCount(CardInstance card) =>
        Enumerable.Range(0, 5).Max(index => RecordedColorCount(card, ColorOrder[index].Letter()));

    internal static int RecordedArrivalMaxColorCount(CardInstance card) =>
        Enumerable.Range(0, 5).Max(index => RecordedArrivalColorCount(card, ColorOrder[index].Letter()));

    /// <summary>The total mana spent to cast this card, as recorded at payment (0 when none recorded).</summary>
    internal static int SpentManaOf(CardInstance card) =>
        int.TryParse(card.TurnBound.Where(effect => effect.Kind == AmountKind).Select(effect => effect.Keyword).FirstOrDefault(),
            System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var amount) ? amount : 0;

    /// <summary>Which spell the restricted mana a cast spent has been recorded under (see <see cref="RecordedRestrictions"/>).</summary>
    internal const string RestrictedKind = "magic.spent-restrictions";

    /// <summary>How many treasure-mana markers the payment spent (see <see cref="MagicMana.TreasureManaKey"/>).</summary>
    internal const string TreasureSpentKind = "magic.treasure-spent";

    // Cast facts kept on the permanent for its own entry triggers: the paying cast record above is
    // consumed when the spell becomes a permanent, but "if {U} was spent to cast it" / "if mana from
    // a Treasure was spent to cast it" checks the cast at trigger resolution. They expire with the turn.
    private const string ArrivalColorsKind = "magic.arrival-cast-colors";
    private const string ArrivalRestrictionsKind = "magic.arrival-cast-restrictions";
    private const string ArrivalTreasureSpentKind = "magic.arrival-treasure-spent";

    internal static string RecordedArrivalColors(CardInstance card) =>
        card.TurnBound.Where(effect => effect.Kind == ArrivalColorsKind).Select(effect => effect.Keyword).FirstOrDefault() ?? string.Empty;

    internal static IReadOnlyList<string> RecordedArrivalRestrictions(CardInstance card) =>
        card.TurnBound.Where(effect => effect.Kind == ArrivalRestrictionsKind && effect.Keyword is { Length: > 0 })
            .Select(effect => effect.Keyword!).Distinct().ToArray();

    internal static int RecordedArrivalTreasureSpent(CardInstance card) =>
        int.TryParse(card.TurnBound.Where(effect => effect.Kind == ArrivalTreasureSpentKind).Select(effect => effect.Keyword).FirstOrDefault(),
            System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var amount) ? amount : 0;

    /// <summary>The restrictions of the restricted mana pools a player holds, snapshot before a payment takes from them.</summary>
    internal static IReadOnlyList<(string Key, int Amount)> RestrictedSnapshot(MatchState state, PlayerId player) =>
        state.Player(player).Resources.Amounts
            .Where(pair => pair.Value > 0 && pair.Key.StartsWith(MagicMana.RestrictedPrefix, StringComparison.Ordinal))
            .Select(pair => (pair.Key, pair.Value)).ToArray();

    /// <summary>
    /// Records which restrictions' mana this cast actually spent (the pools <see cref="MagicMana.Pay"/>
    /// took from, restricted first): the spend riders (SpendManaRider) read this when the spell would
    /// be countered or enters. A fresh cast replaces the previous cast's record entirely.
    /// </summary>
    internal static void RecordRestrictedTakes(MatchState state, PlayerId payer, CardInstanceId spell,
        IReadOnlyList<(string Key, int Amount)> before, int treasureBefore = 0)
    {
        if (state.Cards.TryGet(spell) is not { } card) return;
        card.TurnBound.RemoveAll(effect => effect.Kind is RestrictedKind or TreasureSpentKind);
        var pools = state.Player(payer).Resources;
        foreach (var (key, amount) in before)
        {
            if (pools[key] >= amount) continue;
            var restriction = key[MagicMana.RestrictedPrefix.Length..];
            var separator = restriction.LastIndexOf('|');
            if (separator <= 0) continue;
            restriction = restriction[..separator];
            if (card.TurnBound.All(effect => effect.Kind != RestrictedKind || effect.Keyword != restriction))
                card.TurnBound.Add(new TurnBoundEffect(RestrictedKind, restriction, null));
        }
        // Treasure mana (Alchemist's Talent, Marut, Hired Hexblade): the marker balance fell by what
        // this payment spent; its count also serves "for each mana from a Treasure spent".
        var treasureSpent = treasureBefore > 0 ? treasureBefore - pools[MagicMana.TreasureManaKey] : 0;
        if (treasureSpent > 0)
        {
            if (card.TurnBound.All(effect => effect.Kind != RestrictedKind || effect.Keyword != "treasure"))
                card.TurnBound.Add(new TurnBoundEffect(RestrictedKind, "treasure", null));
            card.TurnBound.Add(new TurnBoundEffect(TreasureSpentKind,
                treasureSpent.ToString(System.Globalization.CultureInfo.InvariantCulture), null));
        }
    }

    /// <summary>The restrictions of mana spent on this card's cast, as recorded at payment.</summary>
    internal static IReadOnlyList<string> RecordedRestrictions(CardInstance card) =>
        card.TurnBound.Where(effect => effect.Kind == RestrictedKind && effect.Keyword is { Length: > 0 })
            .Select(effect => effect.Keyword!).Distinct().ToArray();

    /// <summary>Called as a permanent arrives on the battlefield, before its entry triggers are collected.</summary>
    internal static void Apply(MatchState state, CardInstanceId id, ZoneId from, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(id) is not { } card) return;
        var spent = card.TurnBound.Where(effect => effect.Kind == Kind).Select(effect => effect.Keyword).FirstOrDefault() ?? string.Empty;
        var colorCounts = card.TurnBound.Where(effect => effect.Kind == ColorCountsKind).Select(effect => effect.Keyword).FirstOrDefault() ?? string.Empty;
        var treasureSpent = card.TurnBound
            .Where(effect => effect.Kind == TreasureSpentKind)
            .Select(effect => int.TryParse(effect.Keyword, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var amount) ? amount : 0)
            .FirstOrDefault();
        card.TurnBound.RemoveAll(effect => effect.Kind is Kind or AmountKind or TreasureSpentKind or ColorCountsKind);
        // The spend riders are consumed here: Hall of the Bandit Lord's creature gains haste as it
        // enters; the counter rider was already read while the spell was on the stack.
        var restrictions = RecordedRestrictions(card);
        card.TurnBound.RemoveAll(effect => effect.Kind is RestrictedKind or ArrivalColorsKind or ArrivalRestrictionsKind or ArrivalTreasureSpentKind or ArrivalColorCountsKind);
        if (card.IsFaceDown || from.Kind != ZoneKind.Stack) return;
        var definition = state.Cards.GetDefinition(id);
        // Entry triggers that ask how the spell was cast ("sacrifice it unless {U} was spent to cast
        // it", "if mana from a Treasure was spent to cast it") resolve after the stack record above
        // is gone; keep the fact on the permanent until the turn ends or it leaves the battlefield.
        if (definition.OracleText.Contains("spent to cast", StringComparison.OrdinalIgnoreCase))
        {
            if (spent.Length > 0)
                card.TurnBound.Add(new TurnBoundEffect(ArrivalColorsKind, spent, state.TurnNumber));
            if (colorCounts.Length > 0)
                card.TurnBound.Add(new TurnBoundEffect(ArrivalColorCountsKind, colorCounts, state.TurnNumber));
            foreach (var restriction in restrictions)
                card.TurnBound.Add(new TurnBoundEffect(ArrivalRestrictionsKind, restriction, state.TurnNumber));
            if (treasureSpent > 0)
                card.TurnBound.Add(new TurnBoundEffect(ArrivalTreasureSpentKind,
                    treasureSpent.ToString(System.Globalization.CultureInfo.InvariantCulture), state.TurnNumber));
        }
        if (SpendManaRider.GrantsHaste(restrictions, definition)
            && GrantKeywordUntilEndOfTurnEffect.TryGrant(card, MagicKeywords.Haste, state.TurnNumber))
            runtime.Log($"{definition.Name} gains haste as it enters (mana from Hall of the Bandit Lord was spent on it).");
        // Opal Palace: mana tagged from an Opal spent on its controller's commander puts that
        // many +1/+1 counters on it as it enters, one per cast from the command zone this game.
        foreach (var restriction in restrictions)
        {
            if (!restriction.StartsWith(CommanderManaIdentity.SpentFromPrefix, StringComparison.Ordinal)) continue;
            if (!long.TryParse(restriction.AsSpan(CommanderManaIdentity.SpentFromPrefix.Length),
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var sourceId)) continue;
            if (state.Cards.TryGet(new CardInstanceId(sourceId)) is not { } opalSource
                || !state.Cards.GetDefinition(opalSource.Id).OracleText.Contains(PathManaTriggers.OpalRiderFragment, StringComparison.Ordinal))
                continue;
            if (!CommanderManaIdentity.IsCommanderCard(state, card.Controller, card.Id.Value)) continue;
            var casts = state.Player(card.Controller).Resources[MagicRules.CommanderCastCountKey(card.Id)];
            if (casts > 0)
            {
                runtime.AddCounter(id, MagicCounters.PlusOnePlusOne, (int)Math.Min(int.MaxValue, casts));
                runtime.Log($"{definition.Name} enters with {casts} +1/+1 counter(s) (mana from {state.Cards.GetDefinition(opalSource.Id).Name} was spent to cast your commander).");
            }
        }
        if (spent.Length == 0) return;
        var lines = definition.OracleText.Split('$').Select(line => line.Trim()).ToArray();
        var printed = new XmageCard { Name = definition.Name, Types = definition.Types };
        foreach (var line in lines)
        {
            if (!Read(printed, line, out var counter)) continue;
            var kind = counter ?? (MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) ? MagicCounters.PlusOnePlusOne : "charge");
            runtime.AddCounter(id, kind, spent.Length);
            runtime.Log($"{definition.Name} enters with {spent.Length} {kind} counter(s) for the colors of mana spent to cast it.");
        }
    }

    [GeneratedRegex(@"\A(?<symbols>(?:\{[WUBRG]\})+) was spent to cast (?:~|it|this spell|this creature)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SpentSymbolsCondition();

    [GeneratedRegex(@"\Aat least (?<n>\w+) (?<color>white|blue|black|red|green) mana was spent to cast (?:~|it|this spell|this creature)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AtLeastColorManaCondition();

    [GeneratedRegex(@"\Aat least (?<n>\w+) mana of the same color was spent to cast (?:~|it|this spell|this creature)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AtLeastSameColorManaCondition();

    [GeneratedRegex(@"\Amana from a Treasure was spent to cast (?:~|it|this spell|this creature)\z", RegexOptions.CultureInvariant)]
    private static partial Regex TreasureSpentCondition();

    [GeneratedRegex(@"\Ano mana was spent to cast (?:~|it|this spell|this creature)\z", RegexOptions.CultureInvariant)]
    private static partial Regex NoManaSpentCondition();

    private static int? WordNumber(string word) => word.ToLowerInvariant() switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6,
        "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10, "eleven" => 11, "twelve" => 12,
        _ => int.TryParse(word, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
    };

    private static char? ColorLetter(string word) => word.ToLowerInvariant() switch
    {
        "white" => 'W', "blue" => 'U', "black" => 'B', "red" => 'R', "green" => 'G', _ => null,
    };

    /// <summary>
    /// "if {U} was spent to cast it" / "if {R}{R} was spent to cast it" /
    /// "if at least three white mana was spent to cast this spell" / "if at least three mana of the
    /// same color was spent to cast it" / "if mana from a Treasure was spent to cast it":
    /// the cast facts either as recorded on the stack spell or preserved on the arriving permanent.
    /// </summary>
    internal static Func<CardInstance, bool>? ReadCastCondition(string condition, bool arrival = false, string cardName = "")
    {
        var text = condition.Trim();
        if (cardName.Length > 0)
        {
            text = text.Replace(cardName, "~", StringComparison.Ordinal);
            if (cardName.Contains(',') && cardName[..cardName.IndexOf(',')] is { Length: > 0 } shortName)
                text = text.Replace(shortName, "~", StringComparison.Ordinal);
        }
        int Count(CardInstance card, char letter) => arrival ? RecordedArrivalColorCount(card, letter) : RecordedColorCount(card, letter);
        if (SpentSymbolsCondition().Match(text) is { Success: true } symbols)
        {
            var required = new int[5];
            foreach (Match symbol in Regex.Matches(symbols.Groups["symbols"].Value, @"\{([WUBRG])\}"))
            {
                var index = Array.IndexOf(ColorOrder, symbol.Groups[1].Value[0] switch
                {
                    'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                });
                required[index]++;
            }
            return card => Enumerable.Range(0, 5).All(index => Count(card, ColorOrder[index].Letter()) >= required[index]);
        }
        if (AtLeastColorManaCondition().Match(text) is { Success: true } atLeastColor
            && WordNumber(atLeastColor.Groups["n"].Value) is { } colorCount
            && ColorLetter(atLeastColor.Groups["color"].Value) is { } letter)
            return card => Count(card, letter) >= colorCount;
        if (AtLeastSameColorManaCondition().Match(text) is { Success: true } atLeastSame
            && WordNumber(atLeastSame.Groups["n"].Value) is { } sameCount)
            return card => Enumerable.Range(0, 5).Max(index => Count(card, ColorOrder[index].Letter())) >= sameCount;
        if (TreasureSpentCondition().IsMatch(text))
            return card => (arrival ? RecordedArrivalRestrictions(card) : RecordedRestrictions(card)).Contains("treasure", StringComparer.Ordinal);
        if (!arrival && NoManaSpentCondition().IsMatch(text))
            return card => SpentManaOf(card) == 0;
        return null;
    }
}
