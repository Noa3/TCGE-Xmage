// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast this spell, sacrifice a creature." (CR 601.2b, 601.2h) in front of a spell program the
/// interpreter reads: the program with a <see cref="SacrificeCost"/> paid at casting through the chosen cost cards
/// (MagicCastingSacrificeCosts), whatever the rest of the spell does.
/// </summary>
internal static partial class CastingSacrificeCost
{
    internal sealed record Requirement(int Count, IReadOnlyList<string> Types)
    {
        /// <summary>Whether a permanent with these current card types can be sacrificed for this cost.
        /// Type fields may carry several words ("Goblin Warrior"), so entries are split before matching.</summary>
        internal bool Accepts(IReadOnlyList<string> types) => Types.Count == 0
            ? MagicCardTypes.IsPermanent(types)
            : Types.Any(type => types.Any(entry => entry.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(word => word.Equals(type, StringComparison.OrdinalIgnoreCase))));
    }

    [GeneratedRegex(@"\AAs an additional cost to cast (?<subject>this spell|[^,.$]+), sacrifice (?<n>a|an|two) (?<what>creatures?|artifacts?|lands?|enchantments?|permanents?|artifact or creature|creature or enchantment|creature or land|[Gg]oblins?)\.(?:\s*\$\s*|\s+)(?<rest>\S.*)\z", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Sentence();

    // The pre-modern templating of the same cost (Cycle of Renewal, Roiling Regrowth):
    // "Sacrifice a land. <program>" with no "As an additional cost..." prefix.
    [GeneratedRegex(@"\ASacrifice (?<n>a|an|two) (?<what>creatures?|artifacts?|lands?|enchantments?|permanents?|artifact or creature|creature or enchantment|creature or land)\.(?:\s*\$\s*|\s+)(?<rest>\S.*)\z", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex BareSentence();

    /// <summary>The sacrifice the spell's first sentence demands and the program text after it, or null.</summary>
    internal static (Requirement Requirement, string Program)? Read(CardDefinition definition)
    {
        if (!(definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))) return null;
        var text = definition.OracleText.Trim();
        System.Text.RegularExpressions.Match match;
        if (Sentence().Match(text) is { Success: true } prefixed)
        {
            var subject = prefixed.Groups["subject"].Value;
            if (subject != "this spell" && subject != definition.Name) return null;
            match = prefixed;
        }
        else if (BareSentence().Match(text) is { Success: true } bare) match = bare;
        else return null;
        var what = match.Groups["what"].Value;
        var two = match.Groups["n"].Value == "two";
        // "two creatures", "a creature": the count and the number of the noun agree.
        if (two != (what.EndsWith('s') && !what.Contains(" or ", StringComparison.Ordinal))) return null;
        string[] types = what.TrimEnd('s').ToLowerInvariant() switch
        {
            "creature" => [MagicCardTypes.Creature],
            "artifact" => [MagicCardTypes.Artifact],
            "land" => [MagicCardTypes.Land],
            "enchantment" => [MagicCardTypes.Enchantment],
            "permanent" => [],
            "artifact or creature" => [MagicCardTypes.Artifact, MagicCardTypes.Creature],
            "creature or enchantment" => [MagicCardTypes.Creature, MagicCardTypes.Enchantment],
            "creature or land" => [MagicCardTypes.Creature, MagicCardTypes.Land],
            "goblin" => ["Goblin"],
            _ => ["-"],
        };
        if (types is ["-"]) return null;
        return (new Requirement(two ? 2 : 1, types), match.Groups["rest"].Value.Trim());
    }

    /// <summary>Whether this registered spell is the read program with the cost this text demands.</summary>
    internal static bool Supports(CardDefinition definition, ActivatedAbility spell) => Read(definition) is { } read
        && spell.Costs is [MagicManaCost, SacrificeCost sacrifice] && sacrifice.Count == read.Requirement.Count
        && spell.Id == definition.Id + ":spell";
}

public static partial class SpellInterpreter
{
    // The program after the additional sacrifice cost, read as its own spell, with the sacrifice as a second cost.
    private static ICardAbility? WithCastingSacrifice(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (CastingSacrificeCost.Read(own) is not { } read || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)) return null;
        if (Composed(Derived(own, read.Program), cost) is not ActivatedAbility { Effects.Count: > 0, Costs: [MagicManaCost mana] } program
            || program.Activation.Count != 0 || program.Effects.Any(effect => effect is ResolutionChoiceEffect or OptionalTriggerEffect)
            // "the sacrificed creature's power" names one permanent.
            || read.Requirement.Count != 1 && SacrificedValue.Uses(program)) return null;
        return new ActivatedAbility(program.Id, program.Name, [mana, new SacrificeCost(read.Requirement.Count)], program.Targets,
            program.Effects, own.OracleText);
    }
}
