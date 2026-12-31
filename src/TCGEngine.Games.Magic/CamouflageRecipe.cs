// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class CamouflageRecipe
{
    internal const string Name = "Camouflage";
    private const string Edition = "Limited Edition Alpha";
    private const string Printing = "camouflage|limited-edition-alpha";
    private const string SpellId = Printing + ":spell";
    private const string Text = "Cast Camouflage only during your declare attackers step.$"
        + "This turn, instead of declaring blockers, each defending player chooses any number of creatures they control and divides them into a number of piles equal to the number of attacking creatures for whom that player is the defending player. "
        + "Creatures they control that can block additional creatures may likewise be put into additional piles. "
        + "Assign each pile to a different one of those attacking creatures at random. "
        + "Each creature in a pile that can block the creature that pile is assigned to does so. (Piles can be empty.)";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Green]);

    internal static bool IsAlphaCandidate(CardDefinition card) => card.Name == Name && card.SetCode == Edition;

    // The bundled XMage slot is 96; the corresponding physical printing is lea:187.
    private static bool Matches(CardDefinition card) => IsAlphaCandidate(card)
        && card.Id == Printing && card.CollectorNumber == "96" && card.PrintedManaCost == "{G}"
        && card.OracleText == Text && card.RulesText == Text && card.Types is [MagicCardTypes.Instant]
        && card.ManaValue == 0 && card.ManaColors is ["Green"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.Keywords.Count == 0 && card.Abilities.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? price) =>
        Matches(card) && (price is not { } actual || actual.Value == 0 && actual.Colors.SequenceEqual(Price.Colors))
            ? new(SpellId, Name, [new MagicManaCost(Price)], [], [new CamouflageBlockersEffect()], Text)
            : null;

    internal static bool HasBoundProgram(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            Id: SpellId, Text: Text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects: [CamouflageBlockersEffect], Costs: [MagicManaCost mana],
        }
        && mana.Cost.Value == 0 && mana.Cost.Colors.SequenceEqual(Price.Colors)
        && pool.GetTargetSpecs(card).Count == 0;
}
