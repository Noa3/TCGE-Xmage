// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>Source-verified Oracle corrections for bounded legacy vanilla-creature metadata.</summary>
internal static class CurrentVanillaTypes
{
    private sealed record Correction(string ManaCost, string Power, string Toughness,
        IReadOnlyList<string> LegacyTypes, IReadOnlyList<string> CurrentTypes);

    // Exact observed Oracle identities, not global historical-subtype aliases.
    // Provenance and unchanged printing labels: docs/research/CURRENT_VANILLA_TYPE_CORRECTIONS.json.
    private static readonly IReadOnlyDictionary<string, Correction> Verified = new Dictionary<string, Correction>(StringComparer.Ordinal)
    {
        ["Alpha Tyrranax"] = Create("{4}{G}{G}", "6", "5", "Beast", "Dinosaur Beast"),
        ["Elvish Ranger"] = Create("{2}{G}", "4", "1", "Elf", "Elf Ranger"),
        ["Flameborn Viron"] = Create("{4}{R}{R}", "6", "4", "Insect", "Phyrexian Insect"),
        ["Harrier Naga"] = Create("{2}{G}", "3", "3", "Naga Warrior", "Snake Warrior"),
        ["Loxodon Convert"] = Create("{3}{W}", "4", "2", "Elephant Soldier", "Phyrexian Elephant Soldier"),
        ["Naga Eternal"] = Create("{2}{U}", "3", "2", "Zombie Naga", "Zombie Snake"),
        ["Norwood Ranger"] = Create("{G}", "1", "2", "Elf Scout", "Elf Scout Ranger"),
        ["Quilled Slagwurm"] = Create("{4}{G}{G}{G}", "8", "8", "Wurm", "Phyrexian Wurm"),
        ["Rotted Hystrix"] = Create("{4}{G}", "3", "6", "Beast", "Phyrexian Beast"),
        ["Thraben Purebloods"] = Create("{4}{W}", "3", "5", "Hound", "Dog"),
        ["Trained Jackal"] = Create("{G}", "1", "2", "Hound", "Jackal"),
        ["Vampire Noble"] = Create("{2}{B}", "3", "2", "Vampire", "Vampire Noble"),
        ["Viashino Warrior"] = Create("{3}{R}", "4", "2", "Viashino Warrior", "Lizard Warrior"),
        // Full Oracle reference: docs/research/vanilla-completion/scryfall-vanilla-page-2.json.
        ["Phyrexian Hulk"] = new("{6}", "5", "4",
            Array.AsReadOnly(new[] { "Artifact", "Creature", "Golem" }),
            Array.AsReadOnly(new[] { "Artifact", "Creature", "Phyrexian Golem" })),
    };

    private static Correction Create(string manaCost, string power, string toughness, string legacySubtype, string currentSubtype)
        => new(manaCost, power, toughness,
            Array.AsReadOnly(new[] { "Creature", legacySubtype }),
            Array.AsReadOnly(new[] { "Creature", currentSubtype }));

    internal static IReadOnlyList<string> Read(XmageCard card)
    {
        // Never infer a universal Hound-to-Dog alias: Trained Jackal's Oracle subtype is Jackal.
        // Guard the whole known vanilla identity; changed costs, stats or text are not this record.
        if (Verified.TryGetValue(card.Name, out var correction)
            && card.ManaCost == correction.ManaCost && card.Power == correction.Power && card.Toughness == correction.Toughness
            && card.OracleText.Length == 0 && card.Rules.Count == 0
            && card.Types.SequenceEqual(correction.LegacyTypes, StringComparer.Ordinal))
            return correction.CurrentTypes;
        return card.Types;
    }
}
