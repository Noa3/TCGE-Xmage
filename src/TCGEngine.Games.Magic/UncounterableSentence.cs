// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"~ can't be countered." / "This spell can't be countered." (CR 101.2): a counter of this spell does nothing.</summary>
internal static partial class UncounterableSentence
{
    internal static bool Read(string name, string line)
    {
        var text = line.Trim();
        return text == "This spell can't be countered." || text == $"{name} can't be countered."
            || name.Contains(',') && text == $"{name[..name.IndexOf(',')]} can't be countered.";
    }

    internal static bool Of(CardDefinition definition) =>
        definition.OracleText.Contains("can't be countered.", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(line => Read(definition.Name, line));

    /// <summary>Which spells a static line protects: the spell's definition, its controller, the permanent's controller.</summary>
    internal delegate bool Protects(CardDefinition spell, PlayerId spellController, PlayerId sourceController);

    [GeneratedRegex(@"\A(?:(?<subject>[A-Za-z -]+?) spells|Spells)(?<you> you control)?(?: with (?<stat>power|mana value) (?<n>\d+) or greater)? can't be countered\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex StaticLine();

    private static readonly string[] Types =
        [MagicCardTypes.Creature, MagicCardTypes.Instant, MagicCardTypes.Sorcery, MagicCardTypes.Artifact, MagicCardTypes.Enchantment, "Planeswalker"];

    private static readonly string[] ColorWords = ["White", "Blue", "Black", "Red", "Green"];

    /// <summary>
    /// "Creature spells you control can't be countered.", "Sliver spells can't be countered.", "Instant and sorcery spells you
    /// control can't be countered.", "Green spells you control can't be countered." (CR 101.2): a permanent's static ability that
    /// makes counter effects do nothing to the spells it names. Null when the line is not that sentence.
    /// </summary>
    internal static Protects? ReadStatic(string line)
    {
        if (StaticLine().Match(line.Trim()) is not { Success: true } match) return null;
        var you = match.Groups["you"].Success;
        var alternatives = match.Groups["subject"].Success
            ? match.Groups["subject"].Value.Split([" and ", " or "], StringSplitOptions.None)
            : [""];
        var tests = new List<Func<CardDefinition, bool>>();
        foreach (var alternative in alternatives)
        {
            var words = alternative.Length == 0 ? [] : alternative.Split(' ');
            var checks = new List<Func<CardDefinition, bool>>();
            foreach (var word in words)
            {
                var capital = char.ToUpperInvariant(word[0]) + word[1..];
                if (Types.Contains(capital)) checks.Add(spell => spell.HasType(capital));
                else if (ColorWords.Contains(capital)) checks.Add(spell => spell.ManaColors.Any(color => string.Equals(color.ToString(), capital, StringComparison.OrdinalIgnoreCase)));
                else if (char.IsUpper(word[0]) && word.All(char.IsLetter)) checks.Add(spell => spell.Types.Contains(word, StringComparer.Ordinal));
                else return null;
            }
            tests.Add(spell => checks.All(check => check(spell)));
        }
        Func<CardDefinition, bool> stat = _ => true;
        if (match.Groups["stat"].Success)
        {
            var n = int.Parse(match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
            stat = match.Groups["stat"].Value == "power"
                ? spell => spell.HasType(MagicCardTypes.Creature) && spell.Stats.Power >= n
                : spell => spell.ManaValue >= n;
        }
        return (spell, spellController, sourceController) => (!you || spellController == sourceController)
            && tests.Any(test => test(spell)) && stat(spell);
    }

    private static readonly ConcurrentDictionary<string, Protects[]> ByDefinition = new(StringComparer.Ordinal);

    /// <summary>Whether a face-up permanent's static ability says this spell can't be countered.</summary>
    internal static bool ProtectedByPermanent(MatchState state, CardDefinition spell, PlayerId spellController) =>
        state.Battlefields.Any(permanent => !permanent.IsFaceDown && state.Cards.GetDefinition(permanent.Id) is var source
            && source.OracleText.Contains("can't be countered.", StringComparison.Ordinal)
            && ByDefinition.GetOrAdd(source.Id + "\u0001" + source.OracleText, _ => source.OracleText.Split('$')
                .Select(ReadStatic).OfType<Protects>().ToArray())
                .Any(protects => protects(spell, spellController, permanent.Controller)));
}
