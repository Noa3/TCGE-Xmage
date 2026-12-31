// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PrintedUnblockableCreatures
{
    internal sealed record Recipe(string Cost, int Power, int Toughness, string Subtype);

    // Full normal-layout references: docs/research/UNBLOCKABLE_CREATURE_REFERENCES.json.
    private static readonly IReadOnlyDictionary<string, Recipe> Verified = new Dictionary<string, Recipe>(StringComparer.Ordinal)
    {
        ["Covert Operative"] = new("{4}{U}", 3, 2, "Human Wizard"),
        ["Jhessian Infiltrator"] = new("{G}{U}", 2, 2, "Human Rogue"),
        ["Latch Seeker"] = new("{1}{U}{U}", 3, 1, "Spirit"),
        ["Metathran Soldier"] = new("{1}{U}", 1, 1, "Metathran Soldier"),
        ["Mist-Cloaked Herald"] = new("{U}", 1, 1, "Merfolk Warrior"),
        ["Phantom Ninja"] = new("{1}{U}{U}", 2, 2, "Illusion Ninja"),
        ["Phantom Warrior"] = new("{1}{U}{U}", 2, 2, "Illusion Warrior"),
        ["Plasma Elemental"] = new("{5}{U}", 4, 1, "Elemental"),
        ["Slither Blade"] = new("{U}", 1, 2, "Snake Rogue"),
        ["Talas Warrior"] = new("{1}{U}{U}", 2, 2, "Human Pirate Warrior"),
        ["Tidal Kraken"] = new("{5}{U}{U}{U}", 6, 6, "Kraken"),
        ["Triton Shorestalker"] = new("{U}", 1, 1, "Merfolk Rogue"),
    };

    internal static bool Knows(string name) => Verified.ContainsKey(name);
    internal static Recipe? Read(CardDefinition definition) =>
        Verified.TryGetValue(definition.Name, out var recipe) && definition.PrintedManaCost == recipe.Cost
        && definition.Stats.Power == recipe.Power && definition.Stats.Toughness == recipe.Toughness
        && definition.Types.SequenceEqual(new[] { "Creature", recipe.Subtype }, StringComparer.Ordinal)
        && PrintedRestrictions.IsCannotBeBlockedLine(definition.OracleText, definition.Name) ? recipe : null;

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> fallback) =>
        card.Name == "Slither Blade" && card.ManaCost == "{U}" && card.Power == "1" && card.Toughness == "2"
        && card.Types.SequenceEqual(new[] { "Creature", "Naga Rogue" }, StringComparer.Ordinal)
        && PrintedRestrictions.IsCannotBeBlockedLine(card.OracleText, card.Name)
        && card.Rules.SequenceEqual(XmageCardText.SplitAbilities(card.OracleText), StringComparer.Ordinal)
            ? new[] { "Creature", "Snake Rogue" } : fallback;

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (Read(definition) is null || definition.Costs is not [MagicManaCost printed]) return null;
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, printed.Cost.Colors)) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new UnblockableSelfEffect() }, definition.OracleText);
    }
}
