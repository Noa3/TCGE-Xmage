// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    /// <summary>
    /// One whole printed instruction: "Destroy all &lt;list&gt;." and nothing else in the text.
    /// </summary>
    /// <remarks>
    /// Anchored at both ends on purpose. "Destroy all artifacts. Draw a card." and
    /// "Destroy all lands. Creatures can't be regenerated this turn." both start with a sweep this
    /// reader can perform, and running only the first part of them is the half-card the admission
    /// rule exists to prevent.
    /// </remarks>
    [GeneratedRegex(@"\ADestroy all (?<list>[^.]+)\.\z", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TypedPermanentSweepText();

    /// <summary>The permanent-type words this sweep performs, singular engine type per printed word.</summary>
    /// <remarks>
    /// "creatures" is deliberately absent: <see cref="SweepCreaturesEffect"/> owns that sweep with the
    /// printed regeneration clause and the token handling a creature sweep needs. A list naming
    /// creatures is left to that reader rather than performed without the creatures.
    /// </remarks>
    private static readonly (string Word, string Type)[] SweepableTypes =
    [
        ("lands", MagicCardTypes.Land),
        ("artifacts", MagicCardTypes.Artifact),
        ("enchantments", MagicCardTypes.Enchantment),
    ];

    /// <summary>Basic land subtypes, spelled as the type line spells them.</summary>
    /// <remarks>
    /// "Plains" is its own plural, which is why a word is tried whole before its trailing "s" is cut.
    /// </remarks>
    private static readonly string[] BasicLandSubtypes = ["Plains", "Island", "Swamp", "Mountain", "Forest"];

    private static bool TryReadTypedPermanentSweep(CardDefinition definition, MagicMana.ManaCost? cost,
        out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Destroy all ", StringComparison.OrdinalIgnoreCase)) return false;

        // Which reader owns the sentence is decided by the first word of the list, before anything is
        // refused. "Destroy all creatures …" belongs to SweepCreaturesEffect, and claiming the prefix
        // only to reject it moved 40 Wrath of God and Damnation rows out of the supported ledger -
        // measured, not assumed: the row-by-row inventory diff of that change showed each of them.
        var words = SplitSweepList(text["Destroy all ".Length..].TrimEnd('.'));
        if (words.Count == 0 || !WordIsSweepable(words[0])) return false;

        // Own this prefix: unread restrictions, regeneration instructions and extra effects must not fall back.
        var match = TypedPermanentSweepText().Match(text);
        if (!match.Success || definition.Types.Count == 0 || definition.Types.Any(type =>
                type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)) return true;

        if (!TryReadSweepEffects(match.Groups["list"].Value, out var effects)) return true;

        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), effects, definition.OracleText);
        return true;
    }

    /// <summary>Whether this word is something this reader performs, as a type or a named subtype.</summary>
    private static bool WordIsSweepable(string word) =>
        SweepableTypes.Any(entry => string.Equals(entry.Word, word, StringComparison.OrdinalIgnoreCase))
        || IsSweepableSubtypeWord(word, out _);

    /// <summary>
    /// Reads "lands", "artifacts and enchantments", "Islands", and "Goblins".
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every item must be a word this sweep performs, and the list must be exhausted: "artifacts you
    /// don't control" is a restriction and not a type, and "nonbasic lands" is a filter this reader
    /// does not have. Both refuse the card rather than destroy the unqualified version of it.
    /// </para>
    /// <para>
    /// "or" is refused and is not treated as a comma. "Destroy all lands or all creatures." makes the
    /// chooser pick one pile; destroying both is a different, strictly worse card.
    /// </para>
    /// <para>
    /// A list that mixes permanent types with named subtypes is refused as well. No card prints one,
    /// and inventing the combination would mean performing an instruction nobody has to run.
    /// </para>
    /// </remarks>
    private static bool TryReadSweepEffects(string list, out IReadOnlyList<IEffect> effects)
    {
        effects = Array.Empty<IEffect>();
        if (list.Contains(" or ", StringComparison.OrdinalIgnoreCase)) return false;

        var types = new List<string>();
        var subtypes = new List<IEffect>();

        foreach (var word in SplitSweepList(list))
        {
            var type = SweepableTypes.FirstOrDefault(entry =>
                string.Equals(entry.Word, word, StringComparison.OrdinalIgnoreCase)).Type;

            if (type is not null)
            {
                if (subtypes.Count > 0 || types.Contains(type, StringComparer.Ordinal)) return false;
                types.Add(type);
                continue;
            }

            if (!IsSweepableSubtypeWord(word, out var subtype)) return false;
            if (types.Count > 0) return false;
            subtypes.Add(new SweepSubtypePermanentsEffect(subtype!, word));
        }

        if (types.Count > 0)
        {
            effects = new IEffect[] { new SweepTypedPermanentsEffect(types.ToArray()) };
            return true;
        }

        effects = subtypes;
        return subtypes.Count > 0;
    }

    /// <summary>
    /// Splits "lands", "artifacts and enchantments" and "enchantments, artifacts, and lands".
    /// </summary>
    private static List<string> SplitSweepList(string list)
    {
        var words = new List<string>();

        foreach (var part in list.Split(','))
        {
            var text = part.Trim();

            foreach (var clause in text.Split(new[] { ", and ", " and " }, StringSplitOptions.RemoveEmptyEntries))
            {
                var word = clause.Trim().TrimEnd('.').Trim();

                if (word.StartsWith("and ", StringComparison.OrdinalIgnoreCase))
                    word = word["and ".Length..].Trim();

                if (word.Length > 0) words.Add(word);
            }
        }

        return words;
    }

    /// <summary>
    /// Whether a printed word names a subtype this sweep can match, and which one.
    /// </summary>
    /// <remarks>
    /// The word is taken whole first, then without a trailing "s": "Plains" is its own plural, while
    /// "Islands" and "Goblins" are not. Irregular plurals ("Oxen", "Mice") resolve to nothing and the
    /// card stays refused - a sweep that matched nothing would look like a card that worked.
    /// </remarks>
    private static bool IsSweepableSubtypeWord(string word, out string? subtype)
    {
        subtype = null;
        var trimmed = word.Trim();

        foreach (var candidate in trimmed.EndsWith('s')
            ? new[] { trimmed, trimmed[..^1] }
            : new[] { trimmed })
        {
            var basic = BasicLandSubtypes.FirstOrDefault(name =>
                string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase));
            if (basic is not null)
            {
                subtype = basic;
                return true;
            }

            if (CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(candidate), out var canonical))
            {
                subtype = canonical;
                return true;
            }
        }

        return false;
    }
}
