// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "&lt;Kind&gt; spells you cast cost {N} less to cast." - a static cost reduction of a permanent for its controller's spells
/// (CR 601.2f: it reduces only the generic part). A spell that matches several listed kinds ("Blue spells and red spells")
/// is reduced once.
/// </summary>
internal static partial class KindCostReduction
{
    [GeneratedRegex(@"\A(?<kind>[A-Za-z ,]+?) spells(?: with (?<kw>flying|trample|haste|deathtouch|lifelink|vigilance|reach|menace|defender|flash|first strike|double strike|hexproof|indestructible|ward))? you cast(?: with (?<q>power|mana value|converted mana cost) (?<qn>\d{1,2}) or (?<dir>greater|less))? cost (?:\{(?<n>[1-9][0-9]?)\}|(?<colored>(?:\{[WUBRG]\})+)) less to cast\.(?:\s*This effect reduces only the amount of colored mana you pay\.)?(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"(?: spells)?(?:, and |, | and )", RegexOptions.CultureInvariant)]
    private static partial Regex Separator();

    /// <param name="Amount">The generic amount removed; 0 for a colored reduction.</param>
    /// <param name="Colors">The colored symbols removed, one each ("cost {R}{G} less"); empty for a generic reduction.</param>
    internal sealed record Reduction(string Text, int Amount, IReadOnlyList<MagicColors> Colors, Func<CardDefinition, bool> Applies);

    private static readonly Dictionary<string, string> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["white"] = "W", ["blue"] = "U", ["black"] = "B", ["red"] = "R", ["green"] = "G",
    };

    private static readonly string[] CardTypes =
        [MagicCardTypes.Artifact, MagicCardTypes.Enchantment, MagicCardTypes.Creature, MagicCardTypes.Instant, MagicCardTypes.Sorcery,
         "Planeswalker", "Battle"];

    private static readonly HashSet<string> OtherSubtypes = new(StringComparer.Ordinal) { "Aura", "Equipment", "Vehicle", "Saga" };

    internal static Reduction? Read(string line)
    {
        if (Sentence().Match(line.Trim()) is not { Success: true } match) return null;
        var atoms = Separator().Split(match.Groups["kind"].Value.Trim());
        var tests = atoms.Select(Atom).ToArray();
        if (tests.Length == 0 || tests.Any(test => test is null)) return null;
        Func<CardDefinition, bool> qualifier = _ => true;
        // "Creature spells with flying you cast": the spell has the keyword (printed or read onto the card).
        if (match.Groups["kw"].Success && match.Groups["kw"].Value is var keyword)
            qualifier = definition => definition.HasKeyword(keyword) || definition.HasKeyword(Capitalized(keyword));
        // "Creature spells you cast with power 4 or greater" / "... with mana value 6 or greater": the spell's printed value.
        else if (match.Groups["q"].Success)
        {
            var bound = int.Parse(match.Groups["qn"].Value, System.Globalization.CultureInfo.InvariantCulture);
            var greater = match.Groups["dir"].Value == "greater";
            Func<CardDefinition, long?> value = match.Groups["q"].Value == "power"
                ? definition => definition.Stats.Power
                : definition => MagicPermanentManaValue.OfDefinition(definition);
            qualifier = definition => value(definition) is { } v && (greater ? v >= bound : v <= bound);
        }
        var colored = match.Groups["colored"].Success
            ? match.Groups["colored"].Value.Split(new[] { '{', '}' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(symbol => symbol.ToUpperInvariant() switch
                {
                    "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
                    "R" => MagicColors.Red, _ => MagicColors.Green,
                }).ToArray()
            : Array.Empty<MagicColors>();
        return new Reduction(line.Trim(),
            match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0,
            colored, definition => qualifier(definition) && tests.Any(test => test!(definition)));
    }

    internal static IReadOnlyList<Reduction> Of(string oracleText) =>
        oracleText.Split('$').Select(Read).OfType<Reduction>().ToArray();

    // One listed kind: a color, a card type, "noncreature", "colorless", "historic", "legendary", a subtype, or a color or
    // "colorless" in front of one of those ("Black creature", "Colorless Eldrazi").
    private static Func<CardDefinition, bool>? Atom(string atom)
    {
        var words = atom.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 1) return Word(words[0]);
        if (words.Length == 2 && (Colors.ContainsKey(words[0]) || words[0].Equals("Colorless", StringComparison.OrdinalIgnoreCase))
            && Word(words[0]) is { } first && Word(Capitalized(words[1])) is { } second)
            return definition => first(definition) && second(definition);
        return null;
    }

    private static string Capitalized(string word) => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];

    private static Func<CardDefinition, bool>? Word(string word)
    {
        if (Colors.TryGetValue(word, out var symbol)) return definition => ColorSymbols(definition).Contains(symbol);
        if (word.Equals("Colorless", StringComparison.OrdinalIgnoreCase)) return definition => ColorSymbols(definition).Count == 0;
        if (word.Equals("Noncreature", StringComparison.OrdinalIgnoreCase)) return definition => !definition.HasType(MagicCardTypes.Creature);
        if (word.Equals("Legendary", StringComparison.OrdinalIgnoreCase)) return definition => definition.HasType("Legendary");
        if (word.Equals("Historic", StringComparison.OrdinalIgnoreCase))
            return definition => definition.HasType(MagicCardTypes.Artifact) || definition.HasType("Legendary") || Subtypes(definition).Contains("Saga");
        var cardType = CardTypes.FirstOrDefault(type => type.Equals(word, StringComparison.OrdinalIgnoreCase));
        if (cardType is not null) return definition => definition.HasType(cardType);
        var subtype = Capitalized(word);
        if (OtherSubtypes.Contains(subtype)) return definition => Subtypes(definition).Contains(subtype);
        if (CreatureTypes.All.Contains(subtype, StringComparer.Ordinal))
            return definition => definition.HasType(MagicCardTypes.Creature) && definition.HasKeyword(MagicKeywords.Changeling)
                || Subtypes(definition).Contains(subtype);
        return null;
    }

    private static HashSet<string> Subtypes(CardDefinition definition) =>
        definition.Types.SelectMany(type => type.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToHashSet(StringComparer.Ordinal);

    // CR 202.2: hybrid and Phyrexian symbols color the spell too.
    private static HashSet<string> ColorSymbols(CardDefinition definition) => HybridMana.WithHybridColors(definition.ManaColors, definition.PrintedManaCost)
        .Select(name => name.Trim().ToUpperInvariant() switch
        {
            "W" or "WHITE" => "W", "U" or "BLUE" => "U", "B" or "BLACK" => "B", "R" or "RED" => "R", "G" or "GREEN" => "G", _ => "",
        })
        .Where(symbol => symbol.Length > 0).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"\A(?:(?<kind>[A-Za-z ,]+?) spells|Spells)(?<who> your opponents cast(?: during your turn)?| you cast)? cost (?:\{(?<n>[1-9])\}|\{(?<color>[WUBRG])\}) more to cast\.(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex IncreaseSentence();

    /// <summary>"Noncreature spells cost {1} more to cast." / "... spells your opponents cast cost {N} more to cast." (a tax, CR 601.2f).</summary>
    internal sealed record Increase(string Text, int Amount, string Who, Func<CardDefinition, bool> Applies,
        IReadOnlyList<MagicColors> Colors);

    internal static Increase? ReadIncrease(string line)
    {
        if (IncreaseSentence().Match(line.Trim()) is not { Success: true } match) return null;
        Func<CardDefinition, bool>? applies = _ => true;
        if (match.Groups["kind"].Success)
        {
            var tests = Separator().Split(match.Groups["kind"].Value.Trim()).Select(Atom).ToArray();
            if (tests.Length == 0 || tests.Any(test => test is null)) return null;
            applies = definition => tests.Any(test => test!(definition));
        }
        var who = match.Groups["who"].Value.Trim() switch
        {
            "your opponents cast during your turn" => "opponents-your-turn",
            "your opponents cast" => "opponents",
            "you cast" => "you",
            _ => "all",
        };
        IReadOnlyList<MagicColors> colors = match.Groups["color"].Success
            ? [match.Groups["color"].Value[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black,
                'R' => MagicColors.Red, _ => MagicColors.Green,
            }]
            : Array.Empty<MagicColors>();
        return new Increase(line.Trim(),
            match.Groups["n"].Success ? match.Groups["n"].Value[0] - '0' : 0, who, applies, colors);
    }

    internal static IReadOnlyList<Increase> IncreasesOf(string oracleText) =>
        oracleText.Split('$').Select(ReadIncrease).OfType<Increase>().ToArray();

    /// <summary>The total tax face-up permanents put on this spell cast by <paramref name="player"/>.</summary>
    internal static int IncreaseFor(MatchState state, CardDefinition spell, PlayerId player) => state.Battlefields
        .Where(permanent => !permanent.IsFaceDown)
        .Sum(permanent =>
        {
            var source = state.Cards.GetDefinition(permanent.Id);
            return IncreasesOf(source.OracleText)
                .Where(tax => tax.Applies(spell) && HoldsAtBand(permanent, source, tax.Text) && tax.Who switch
                {
                    "all" => true,
                    "you" => permanent.Controller == player,
                    "opponents" => permanent.Controller != player,
                    // "Spells your opponents cast during your turn cost {1} more" (Paladin Class level 1).
                    "opponents-your-turn" => permanent.Controller != player && state.IsActivePlayer(permanent.Controller),
                    _ => false,
                })
                .Sum(tax => tax.Amount);
        });

    /// <summary>The colored symbols face-up permanents add to this spell cast by <paramref name="player"/> ("Black spells you cast cost {B} more").</summary>
    internal static IReadOnlyList<MagicColors> ColoredIncreaseFor(MatchState state, CardDefinition spell, PlayerId player) => state.Battlefields
        .Where(permanent => !permanent.IsFaceDown)
        .SelectMany(permanent =>
        {
            var source = state.Cards.GetDefinition(permanent.Id);
            return IncreasesOf(source.OracleText)
                .Where(tax => tax.Applies(spell) && HoldsAtBand(permanent, source, tax.Text) && tax.Who switch
                {
                    "all" => true,
                    "you" => permanent.Controller == player,
                    "opponents" => permanent.Controller != player,
                    "opponents-your-turn" => permanent.Controller != player && state.IsActivePlayer(permanent.Controller),
                    _ => false,
                })
                .SelectMany(tax => tax.Colors);
        }).ToArray();

    /// <summary>The total generic reduction the face-up permanents of <paramref name="player"/> give this spell.</summary>
    internal static int For(MatchState state, CardDefinition spell, PlayerId player) => state.Battlefields
        .Where(permanent => !permanent.IsFaceDown && permanent.Controller == player)
        .Sum(permanent =>
        {
            var source = state.Cards.GetDefinition(permanent.Id);
            return Of(source.OracleText)
                .Where(r => r.Applies(spell) && HoldsAtBand(permanent, source, r.Text))
                .Sum(r => r.Amount);
        });

    /// <summary>
    /// The colored symbols face-up permanents of <paramref name="player"/> remove from this spell
    /// ("Legendary spells you cast cost {R}{G} less to cast.", Bard Class level 2): one mana of each
    /// named color, taken from the spell's colored cost where it has that color to give.
    /// </summary>
    internal static IReadOnlyList<MagicColors> ColoredFor(MatchState state, CardDefinition spell, PlayerId player) =>
        state.Battlefields
            .Where(permanent => !permanent.IsFaceDown && permanent.Controller == player)
            .SelectMany(permanent =>
            {
                var source = state.Cards.GetDefinition(permanent.Id);
                return Of(source.OracleText)
                    .Where(r => r.Applies(spell) && HoldsAtBand(permanent, source, r.Text))
                    .SelectMany(r => r.Colors);
            }).ToArray();

    // A reduction printed in a Class band holds only at that band's level (CR 716.2).
    private static bool HoldsAtBand(CardInstance permanent, CardDefinition source, string text) =>
        permanent.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(source, text);
}
