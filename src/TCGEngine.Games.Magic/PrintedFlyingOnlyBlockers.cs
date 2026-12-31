// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PrintedFlyingOnlyBlockers
{
    internal sealed record Recipe(string Cost, int Power, int Toughness, string Subtype);

    // Full normal-layout references: docs/research/FLYING_ONLY_BLOCKER_REFERENCES.json.
    private static readonly IReadOnlyDictionary<string, Recipe> Verified = new Dictionary<string, Recipe>(StringComparer.Ordinal)
    {
        ["Belbe's Percher"] = new("{2}{B}", 2, 2, "Bird"),
        ["Cloud Djinn"] = new("{5}{U}", 5, 4, "Djinn"),
        ["Cloud Dragon"] = new("{5}{U}", 5, 4, "Illusion Dragon"),
        ["Cloud Elemental"] = new("{2}{U}", 2, 3, "Elemental"),
        ["Cloud Pirates"] = new("{U}", 1, 1, "Human Pirate"),
        ["Cloud Spirit"] = new("{2}{U}", 3, 1, "Spirit"),
        ["Hoverguard Observer"] = new("{2}{U}{U}", 3, 3, "Drone"),
        ["Rishadan Airship"] = new("{2}{U}", 3, 1, "Human Pirate"),
        ["Scrapskin Drake"] = new("{2}{U}", 2, 3, "Zombie Drake"),
        ["Skywinder Drake"] = new("{2}{U}", 3, 1, "Drake"),
        ["Stratozeppelid"] = new("{4}{U}", 4, 4, "Beast"),
        ["Stronghold Zeppelin"] = new("{2}{U}{U}", 3, 3, "Human"),
        ["Tattered Haunter"] = new("{1}{U}", 2, 1, "Spirit"),
        ["Vaporkin"] = new("{1}{U}", 2, 1, "Elemental"),
        ["Wanderlight Spirit"] = new("{2}{U}", 2, 3, "Spirit"),
        ["Welkin Tern"] = new("{1}{U}", 2, 1, "Bird"),
    };

    internal static bool Knows(string name) => Verified.ContainsKey(name);
    private static bool WholeText(string text, string name) =>
        text.Trim().Split('$', StringSplitOptions.TrimEntries) is [var keyword, var restriction]
        && keyword.Equals("Flying", StringComparison.OrdinalIgnoreCase)
        && PrintedRestrictions.IsFlyingOnlyBlockerLine(restriction, name);

    internal static Recipe? Read(CardDefinition definition) =>
        Verified.TryGetValue(definition.Name, out var recipe) && definition.PrintedManaCost == recipe.Cost
        && definition.Stats.Power == recipe.Power && definition.Stats.Toughness == recipe.Toughness
        && definition.Types.SequenceEqual(new[] { "Creature", recipe.Subtype }, StringComparer.Ordinal)
        && WholeText(definition.OracleText, definition.Name) ? recipe : null;

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (Read(definition) is null || definition.Costs is not [MagicManaCost printed]) return null;
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, printed.Cost.Colors)) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new FlyingOnlyBlockerEffect() }, definition.OracleText);
    }
}
