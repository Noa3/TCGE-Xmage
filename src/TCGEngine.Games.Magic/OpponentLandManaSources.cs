// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class OpponentLandManaSources
{
    internal const string Modern = "{T}: Add one mana of any color that a land an opponent controls could produce.";
    internal const string Legacy = "{tap}: Add one mana of any color that a land an opponent controls could produce.";
    internal static bool IsCreature(string name) => name is "Sylvok Explorer" or "Quirion Explorer";
    internal static bool Knows(string name) => name is "Fellwar Stone" or "Exotic Orchard" || IsCreature(name);
    internal static IReadOnlyList<string> TypesFor(string name) => name switch
    {
        "Exotic Orchard" => new[] { MagicCardTypes.Land },
        "Sylvok Explorer" => new[] { MagicCardTypes.Creature, "Human Druid" },
        "Quirion Explorer" => new[] { MagicCardTypes.Creature, "Elf Druid Scout" },
        _ => new[] { MagicCardTypes.Artifact }
    };
    internal static bool CompleteText(string text) => text.Trim() is Modern or Legacy;
    internal static ICardAbility? ReadAbility(XmageCard card, string text)
    {
        var creature = IsCreature(card.Name);
        if (!Knows(card.Name) || !CompleteText(text)
            || !card.Types.SequenceEqual(TypesFor(card.Name), StringComparer.Ordinal)
            || card.ManaCost != (creature ? "{1}{G}" : card.Name == "Fellwar Stone" ? "{2}" : "")
            || creature && (card.Power != "1" || card.Toughness != "1")) return null;
        return new ActivatedAbility(card.Id + ":tap_opponent_land_mana", "Add opponent-land mana",
            new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
            new IEffect[] { new AddOpponentLandManaEffect() }, text, isManaAbility: true);
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        var creature = IsCreature(definition.Name);
        if ((!creature && definition.Name != "Fellwar Stone")
            || definition.PrintedManaCost != (creature ? "{1}{G}" : "{2}")
            || !definition.Types.SequenceEqual(TypesFor(definition.Name), StringComparer.Ordinal)
            || creature && (definition.Stats.Power != 1 || definition.Stats.Toughness != 1)
            || !CompleteText(definition.OracleText)) return null;
        // A standing tap ability is not an enters-the-battlefield instruction.
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(creature ? 1 : 2,
                creature ? new[] { MagicColors.Green } : Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText);
    }
}
