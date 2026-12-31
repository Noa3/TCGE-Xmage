// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Rolling a die (CR 706) for the cards that print one: the roll itself, the printed results table (CR 706.3) or the
/// sentence that uses the result (CR 706.4), and the list of cards whose die-roll abilities the rules run.
/// </summary>
/// <remarks>
/// <para>
/// <b>One ability, read whole.</b> CR 706.3b makes the instruction to roll, the results table and the effects of its rows
/// one ability. The catalogue prints every row of a table as a field of its own ("1-9 &amp; You gain 1 life."), so the
/// reader first joins the roll and its rows into one field (<see cref="MergeFields"/>). A field without a table names what
/// the result does in the sentence after the roll ("You create a number of Treasure tokens equal to the result."); that
/// sentence is written out once per possible result (<see cref="ReadResultSentence"/>), the way a counted amount is read
/// once per value. Either way every row is read by the reader the engine already trusts for that kind of ability, and the
/// head (trigger, cost or spell) by the shared trigger and activation readers. A row that does not read, a row whose
/// instruction is not one of <see cref="IsPlainRowEffect"/>, a written-out amount the reader did not take, a table that
/// does not cover the die exactly once, or a die with a modifier ("and add ...") leaves the whole ability unread.
/// </para>
/// <para>
/// <b>The roll comes from the match's seeded stream</b> (<see cref="Roll"/>), the stream the planar die draws from, so a
/// replay or a restored snapshot rolls the same numbers; every seat sees the roll in <see cref="PlayerView.RandomOutcomes"/>
/// under the card's name. A match whose decks hold none of these cards draws nothing new and plays exactly as before.
/// </para>
/// <para>
/// <b>What is not modelled, and why the list below is closed.</b> No card here modifies or replaces a roll (Pixie Guide,
/// Barbarian Class, Wyll, Krark's Other Thumb: CR 706.2b, 706.6) or triggers on one (Brazen Dwarf, Feywild Trickster;
/// CR 706.7 also fires those on the planar die). Those cards stay unread, so no match can hold a card that would change or
/// watch a roll made here. A card joins <see cref="Cards"/> only when its whole printed text reads, its rows are plain
/// instructions, and a test rolls every row of its table.
/// </para>
/// </remarks>
internal static partial class MagicDieRolls
{
    /// <summary>
    /// The die-roll cards the rules run, by English name (CR 706). Each is verified against its Oracle text and rolled
    /// through every row of its results table (or every result its sentence names) by <c>DieRollCardTests</c>; every other
    /// card that prints a die roll keeps that text unread and is refused at admission.
    /// </summary>
    internal static readonly IReadOnlySet<string> Cards = new HashSet<string>(StringComparer.Ordinal)
    {
        // Results tables (CR 706.3).
        "Sylvan Shepherd", "Hoarding Ogre", "Swarming Goblins", "Lightfoot Rogue", "Chaos Channeler", "Herald of Hadar",
        "Nothic", "Recruitment Drive", "Farideh's Fireball",
        // A sentence that uses the result (CR 706.4).
        "Ancient Copper Dragon", "Ancient Gold Dragon", "Dissatisfied Customer", "Non-Human Cannonball",
        "Vegetation Abomination", "Painiac", "Chicken Egg", "Box of Freerange Goblins", "Growth Spurt",
    };

    internal static bool IsImplemented(string name) => Cards.Contains(name);

    /// <summary>Joins the rows of a results table onto the field that rolls (internal text only, never printed).</summary>
    internal const string TableSeparator = " \u2016 ";

    private const string Die = @"(?<roll>[Rr]oll a (?:d(?<sides>4|6|8|10|12|20)|(?<named>four|six|eight|ten|twelve|twenty)-sided die))";

    // "Roll a d20." closing a field: the whole field, a spell's earlier sentences, a trigger's head or an activation's cost
    // before it.
    [GeneratedRegex(@"\A(?:(?<lead>.+?)(?<join>, |: |\. ))?" + Die + @"\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex RollField();

    // "..., roll a six-sided die. <one sentence about the result>" (CR 706.4: no results table).
    [GeneratedRegex(@"\A(?:(?<lead>.+?)(?<join>, |: |\. ))?" + Die + @"\. (?<rest>[A-Z][^.]*\.)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RollWithResult();

    // One printed striation: "1-9 & ...", "10—19 & ...", "1--9 & ...", "20 & ...", "15+ & ...", "9 or less & ..." (the
    // catalogue writes the table's "|" as "&", because "|" separates its columns).
    [GeneratedRegex(@"\A(?<min>\d{1,3})(?:\s*(?:--|-|\u2013|\u2014)\s*(?<max>\d{1,3})|(?<plus>\+)|(?<less> or less))?\s*&\s*(?<text>\S.*)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex TableRow();

    // A flavor word heading a row ("Trapped! — You lose 3 life.") names the row without changing it (CR 207.2d).
    [GeneratedRegex(@"\A[A-Z][A-Za-z'\u2019!]*(?: [A-Za-z'\u2019!]+){0,3} (?:\u2014|--) (?=[A-Z])", RegexOptions.CultureInvariant)]
    private static partial Regex RowFlavorWord();

    /// <summary>A die-roll ability as printed: what comes before the roll, the die, and what each result does.</summary>
    internal sealed record Program(string Lead, string Join, int Sides, IReadOnlyList<Row> Rows);

    /// <summary>
    /// What one range of results does (CR 706.3a): its printed label, the instruction text (null: nothing happens), and for
    /// a written-out result sentence the amount the instruction must carry.
    /// </summary>
    internal sealed record Row(int Min, int Max, string Label, string? Text, int? Amount = null);

    /// <summary>
    /// The card's fields with every die-roll field followed by its results table joined into one field; all other fields
    /// unchanged. A table is joined only when at least two rows follow the roll.
    /// </summary>
    internal static IEnumerable<string> MergeFields(IEnumerable<string> fields)
    {
        var parts = fields.ToArray();
        if (!parts.Any(part => TableRow().IsMatch(part.Trim()))) return parts;
        var merged = new List<string>(parts.Length);
        for (var i = 0; i < parts.Length; i++)
        {
            var field = parts[i].Trim();
            var j = i + 1;
            while (j < parts.Length && TableRow().IsMatch(parts[j].Trim())) j++;
            if (j - i - 1 >= 2 && RollField().IsMatch(field))
            {
                merged.Add(field + TableSeparator + string.Join(TableSeparator, parts[(i + 1)..j].Select(row => row.Trim())));
                i = j - 1;
                continue;
            }
            merged.Add(parts[i]);
        }
        return merged;
    }

    /// <summary>The die-roll program one field prints (a joined results table or a result sentence), or null.</summary>
    internal static Program? Read(string field) => ReadTable(field) ?? ReadResultSentence(field);

    private static int SidesOf(Match roll) => roll.Groups["sides"].Success
        ? int.Parse(roll.Groups["sides"].Value, CultureInfo.InvariantCulture)
        : roll.Groups["named"].Value switch { "four" => 4, "six" => 6, "eight" => 8, "ten" => 10, "twelve" => 12, _ => 20 };

    /// <summary>
    /// The results table of a joined field, or null when the field is not one, a row label cannot be read, or the rows do
    /// not cover the die's results 1..N exactly once in order (CR 706.1a, 706.3a).
    /// </summary>
    internal static Program? ReadTable(string field)
    {
        var parts = field.Split(TableSeparator);
        if (parts.Length < 3 || RollField().Match(parts[0]) is not { Success: true } roll) return null;
        var sides = SidesOf(roll);
        var rows = new List<Row>();
        var next = 1;
        for (var i = 1; i < parts.Length; i++)
        {
            if (TableRow().Match(parts[i]) is not { Success: true } row) return null;
            var min = int.Parse(row.Groups["min"].Value, CultureInfo.InvariantCulture);
            var max = row.Groups["max"].Success ? int.Parse(row.Groups["max"].Value, CultureInfo.InvariantCulture)
                : row.Groups["plus"].Success ? sides : min;
            // "9 or less": every result up to the number (CR 706.3a); an unmodified roll starts at 1.
            if (row.Groups["less"].Success) (min, max) = (1, min);
            if (min != next || max < min || max > sides) return null;
            var label = parts[i][..parts[i].IndexOf('&', StringComparison.Ordinal)].Trim();
            rows.Add(new Row(min, max, label, RowFlavorWord().Replace(row.Groups["text"].Value.Trim(), string.Empty)));
            next = max + 1;
        }
        if (next != sides + 1) return null;
        return new Program(roll.Groups["lead"].Value, roll.Groups["join"].Value, sides, ThoseTokens(rows));
    }

    // "Create two of those tokens." names the token of the row above it (Swarming Goblins): written out, the row reads.
    [GeneratedRegex(@"\ACreate (?<n>two|three|four|five) of those tokens\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThoseTokensRow();

    [GeneratedRegex(@"\ACreate an? (?<token>[^.""]+?) token\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SingleTokenRow();

    private static IReadOnlyList<Row> ThoseTokens(List<Row> rows)
    {
        // "Those tokens" are the ones the table last described one of (row 10-19 and row 20 both name row 1-9's token).
        string? token = null;
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Text is not { } text) continue;
            if (SingleTokenRow().Match(text) is { Success: true } single)
                token = single.Groups["token"].Value;
            else if (ThoseTokensRow().Match(text) is { Success: true } those && token is not null)
                rows[i] = rows[i] with { Text = $"Create {those.Groups["n"].Value} {token} tokens." };
        }
        return rows;
    }

    // The sentence after the roll, written once per result (CR 706.4).
    [GeneratedRegex(@"\A(?<pre>[^.]*?)\ba number of (?<thing>[^.]+? tokens\b[^.]*?) equal to the result\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberOfTokensEqual();

    [GeneratedRegex(@"\A(?<pre>[^.]*?)\b(?<noun>cards|life) equal to the result\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CardsOrLifeEqual();

    [GeneratedRegex(@"\A(?<pre>[^.]*\bX\b[^.]*), where X is the result(?: minus (?<minus>\d))?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex WhereXIsTheResult();

    [GeneratedRegex(@"\AIf the result is (?<n>\d{1,2}) or less, (?<then>[^.]*\bthat much\b[^.]*\.)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ResultOrLessThatMuch();

    [GeneratedRegex(@"\AIf (?:you roll a|the result is) (?<n>\d{1,2}), (?<then>[^.]+\.)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ResultIs();

    private static readonly string[] Words =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
        "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty",
    ];

    private static string Capitalized(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>
    /// A field that rolls and then says in one sentence what the result does, written out as one row per result, or null.
    /// The forms: "a number of ... tokens equal to the result", "cards / life equal to the result", "..., where X is the
    /// result [minus N]", "If the result is N or less, ... that much ...", "If you roll a N / If the result is N, ...".
    /// </summary>
    internal static Program? ReadResultSentence(string field)
    {
        if (field.Contains(TableSeparator, StringComparison.Ordinal)
            || RollWithResult().Match(field.Trim()) is not { Success: true } roll) return null;
        var sides = SidesOf(roll);
        var rest = roll.Groups["rest"].Value;
        var rows = new List<Row>(sides);
        for (var result = 1; result <= sides; result++)
        {
            var label = result.ToString(CultureInfo.InvariantCulture);
            if (NumberOfTokensEqual().Match(rest) is { Success: true } tokens)
            {
                var thing = tokens.Groups["thing"].Value;
                var count = result == 1 ? (thing[0] is 'a' or 'e' or 'i' or 'o' or 'u' ? "an" : "a") : Words[result];
                var noun = result == 1 ? Regex.Replace(thing, @"\btokens\b", "token") : thing;
                rows.Add(new Row(result, result, label, Capitalized(tokens.Groups["pre"].Value + count + " " + noun + "."), result));
            }
            else if (CardsOrLifeEqual().Match(rest) is { Success: true } equal)
            {
                var pre = equal.Groups["pre"].Value;
                var text = equal.Groups["noun"].Value == "life" ? pre + FormattableString.Invariant($"{result} life.")
                    : pre + (result == 1 ? "a card." : FormattableString.Invariant($"{result} cards."));
                rows.Add(new Row(result, result, label, Capitalized(text), result));
            }
            else if (WhereXIsTheResult().Match(rest) is { Success: true } where)
            {
                var value = result - (where.Groups["minus"].Success ? int.Parse(where.Groups["minus"].Value, CultureInfo.InvariantCulture) : 0);
                // "+0/+0" changes nothing: that result does nothing (CR 706.4).
                rows.Add(value <= 0 ? new Row(result, result, label, null)
                    : new Row(result, result, label,
                        Regex.Replace(where.Groups["pre"].Value, @"\bX\b", value.ToString(CultureInfo.InvariantCulture)) + ".", value));
            }
            else if (ResultOrLessThatMuch().Match(rest) is { Success: true } less)
            {
                var limit = int.Parse(less.Groups["n"].Value, CultureInfo.InvariantCulture);
                rows.Add(result > limit ? new Row(result, result, label, null)
                    : new Row(result, result, label,
                        Capitalized(less.Groups["then"].Value.Replace("that much", result.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)),
                        result));
            }
            else if (ResultIs().Match(rest) is { Success: true } exact)
            {
                var named = int.Parse(exact.Groups["n"].Value, CultureInfo.InvariantCulture);
                if (named < 1 || named > sides) return null;
                rows.Add(new Row(result, result, label, result == named ? Capitalized(exact.Groups["then"].Value) : null));
            }
            else return null;
        }
        return rows.Any(row => row.Text is not null)
            ? new Program(roll.Groups["lead"].Value, roll.Groups["join"].Value, sides, rows) : null;
    }

    /// <summary>
    /// Row instructions a die roll may run directly (<see cref="DieRollEffect"/> executes them itself, the way a coin flip
    /// runs its branches): effects whose own resolution is the whole instruction, with no question, no stack interaction and
    /// nothing the rules module completes around them. Each is pinned by a card test.
    /// </summary>
    internal static bool IsPlainRowEffect(IEffect effect) => effect is ChangeLifeEffect { Value: StaticValue } or ChangeLifeForEachEffect
        or DrawCardsEffect { Who: null, Value: StaticValue } or DamagePlayerEffect { Who: null or "each player" or "each opponent" }
        or CreateTokenEffect { Amount: StaticValue, Tapped: false, CounterType: null, CounterAmount: null }
        or NamedCounterOnSourceEffect or ImpulseExileEffect or AttackSelfPumpEffect or GrantSourceKeywordEffect
        or SacrificeSourceEffect or ModifyStatsEffect { DurationText: "until end of turn" };

    /// <summary>The amount an instruction carries, for checking a written-out result sentence was read with its number.</summary>
    private static int? AmountOf(IEffect effect) => effect switch
    {
        ChangeLifeEffect { Value: StaticValue value } => Math.Abs(value.Value),
        DrawCardsEffect { Value: StaticValue value } => value.Value,
        CreateTokenEffect { Amount: StaticValue value } => value.Value,
        DamagePlayerEffect damage => damage.Amount,
        AttackSelfPumpEffect pump => pump.Power,
        ModifyStatsEffect stats => stats.Power,
        _ => null,
    };

    /// <summary>
    /// The rows of a die-roll program read by <paramref name="readRow"/>, or null when a row does not read, runs anything
    /// but plain instructions, or (for a written-out result) does not carry its number. A row without text does nothing.
    /// </summary>
    internal static IReadOnlyList<DieRollRow>? ReadRows(Program program, Func<string, IReadOnlyList<IEffect>?> readRow)
    {
        var rows = new List<DieRollRow>();
        foreach (var row in program.Rows)
        {
            if (row.Text is null)
            {
                rows.Add(new DieRollRow(row.Min, row.Max, row.Label, []));
                continue;
            }
            if (readRow(row.Text) is not { Count: > 0 } effects || !effects.All(IsPlainRowEffect)
                || row.Amount is { } amount && !effects.Any(effect => AmountOf(effect) == amount)) return null;
            rows.Add(new DieRollRow(row.Min, row.Max, row.Label, effects));
        }
        return rows;
    }

    /// <summary>
    /// A row's text as the trigger and activation body reader reads it: lower-cased first word, and as fallbacks the card's
    /// own name written as "this creature" / "this artifact" (CR 201.5) and "A and you B." as the two sentences it is.
    /// </summary>
    internal static IReadOnlyList<IEffect>? ReadAbilityRow(string row, string cardName, IReadOnlyList<string> types,
        Func<string, IReadOnlyList<IEffect>?> read)
    {
        static string Lower(string text) => char.ToLowerInvariant(text[0]) + text[1..];
        if (read(Lower(row)) is { Count: > 0 } plain) return plain;
        var self = types.Contains(MagicCardTypes.Creature) ? "this creature" : types.Contains(MagicCardTypes.Artifact) ? "this artifact" : null;
        if (self is not null && row.StartsWith(cardName + " ", StringComparison.Ordinal)
            && read(self + row[cardName.Length..]) is { Count: > 0 } named) return named;
        var and = row.IndexOf(" and you ", StringComparison.Ordinal);
        return and > 0 && read(Lower(row[..and]) + ". You " + row[(and + " and you ".Length)..]) is { Count: > 0 } split ? split : null;
    }

    /// <summary>
    /// Rolls one die of <paramref name="sides"/> faces for the ability's controller (CR 706.1a: N equally likely results
    /// 1..N) from the match's seeded stream, shows it to every seat and writes the log line. <paramref name="printedName"/>
    /// is the name of the card whose text holds the roll.
    /// </summary>
    internal static int Roll(EffectContext context, int sides, string printedName)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = context.Runtime.Rng.NextUnbiasedInt(sides) + 1;
        // Barbarian Class (CR 614): "roll that many dice plus one and ignore the lowest roll." This
        // engine rolls one die per event, so the replacement rolls a second die and keeps the higher.
        var replaced = DiceRollTriggers.ReplacementApplies(context.State, context.Controller);
        if (replaced)
        {
            var extra = context.Runtime.Rng.NextUnbiasedInt(sides) + 1;
            result = Math.Max(result, extra);
        }
        var card = RollingCard(context, printedName);
        // Every seat sees the roll the rule just made; recording draws nothing. A face-down source keeps its name hidden
        // and is captioned the way the engine labels face-down permanents elsewhere.
        context.State.RandomOutcomes.Record(context.Controller, RandomOutcomeKind.Die, sides, [result], card ?? FaceDownCaption);
        var player = context.State.Player(context.Controller).DisplayName;
        if (card is null)
            context.Runtime.Log($"{player} rolls {result} on a d{sides}." + (replaced ? " (An extra die is rolled and the lowest ignored.)" : ""));
        else
            context.Runtime.Log($"{player} rolls {result} on a d{sides} for {card}." + (replaced ? " (An extra die is rolled and the lowest ignored.)" : ""));
        // "Whenever you roll one or more dice" watches the roll event, replacement included (CR 706.2).
        context.Runtime.ReportDiceRoll(context.Controller, replaced ? 2 : 1);
        return result;
    }

    /// <summary>The caption of a roll whose source is face down (its name is hidden information).</summary>
    internal const string FaceDownCaption = "Face-down permanent";

    /// <summary>
    /// The name of the card whose ability rolls, or null when that card is face down. A token that has left the battlefield
    /// no longer exists (CR 111.7, 704.5d); its roll is shown under the printed name of the text that rolls.
    /// </summary>
    private static string? RollingCard(EffectContext context, string printedName) =>
        context.State.Cards.TryGet(context.Resolution.Source) is not { } source ? printedName
        : source.IsFaceDown ? null
        : context.State.Cards.TryGetDefinition(source.DefinitionId, out var definition) ? definition.Name : printedName;

    /// <summary>Whether two roll programs are the same die with the same instructions, row by row.</summary>
    internal static bool Same(DieRollEffect expected, DieRollEffect actual) =>
        expected.Sides == actual.Sides && expected.Rows.Count == actual.Rows.Count
        && expected.Rows.Zip(actual.Rows).All(pair => pair.First.Min == pair.Second.Min && pair.First.Max == pair.Second.Max
            && pair.First.Effects.Select(effect => effect.Id + ":" + AmountOf(effect)).SequenceEqual(
                pair.Second.Effects.Select(effect => effect.Id + ":" + AmountOf(effect))));

    /// <summary>The fields of a definition's printed text that hold a die-roll program (tables joined).</summary>
    internal static IEnumerable<string> DieFields(string oracleText) =>
        MergeFields(oracleText.Split('$')).Select(field => field.Trim()).Where(field => Read(field) is not null);
}

/// <summary>One row of a read die-roll program: the results it covers and the instructions it runs (none: nothing).</summary>
internal sealed record DieRollRow(int Min, int Max, string Label, IReadOnlyList<IEffect> Effects);

/// <summary>
/// "Roll a d20." and what its result does (CR 706.3-706.4): rolls once for the ability's controller and runs the row whose
/// range holds the result. Always the program's last instruction.
/// </summary>
internal sealed class DieRollEffect : EffectComponent
{
    public DieRollEffect(int sides, IReadOnlyList<DieRollRow> rows, string printedName)
    {
        Sides = sides;
        Rows = rows.ToArray();
        PrintedName = printedName;
    }

    internal int Sides { get; }

    /// <summary>The card whose printed text holds this roll (the caption when its source no longer exists).</summary>
    internal string PrintedName { get; }

    internal IReadOnlyList<DieRollRow> Rows { get; }

    public override string Id => FormattableString.Invariant($"die-roll:d{Sides}:") + string.Join("|", Rows.Select(row =>
        FormattableString.Invariant($"{row.Min}-{row.Max}>") + string.Join("+", row.Effects.Select(effect => effect.Id))));

    public override string Describe() => FormattableString.Invariant($"roll a d{Sides}");

    public override void Resolve(EffectContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // CR 706.3b: the roll and the effect its result names are one ability; nobody gets priority in between.
        var result = MagicDieRolls.Roll(context, Sides, PrintedName);
        if (Rows.FirstOrDefault(row => row.Min <= result && result <= row.Max) is not { } row) return;
        foreach (var effect in row.Effects)
            EffectExecutor.Execute(effect, context);
    }
}
