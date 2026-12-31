// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BenalishHeroRecipe
{
    internal const string Name = "Benalish Hero";
    private const string AlphaId = "benalish-hero|limited-edition-alpha";
    private const string Edition = "Limited Edition Alpha";
    private const string Text = "Banding (Any creatures with banding, and up to one without, can attack in a band. "
        + "Bands are blocked as a group. If any creatures with banding you control are blocking or being blocked by a creature, "
        + "you divide that creature's combat damage, not its controller, among any of the creatures it's being blocked by or is blocking.)";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.White]);

    // lea:4 uses slot 188 in the bundled catalogue. Other Alpha-edition rows with this name are refused.
    private static bool IsAlpha(string name, string id, string edition, string slot) =>
        (name, id, edition, slot) == (Name, AlphaId, Edition, "188");

    /// <summary>
    /// Rows of the Alpha edition named Benalish Hero go through this exact program; every other printing of a banding
    /// creature is read generically (the keyword is honoured wherever it sits).
    /// </summary>
    internal static bool Owns(string name, string edition) => name == Name && edition == Edition;

    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (!Owns(card.Name, card.SetName)) return null;
        if (!IsAlpha(card.Name, card.Id, card.SetName, card.CollectorNumber)) return new([], [card.OracleText], []);
        return card.ManaCost == "{W}" && card.OracleText == Text
            && card.Types is [MagicCardTypes.Creature, "Human Soldier"]
            && card.Power == "1" && card.Toughness == "1" && card.Loyalty is null
            ? new([], [], [MagicKeywords.Banding]) : new([], [card.OracleText], []);
    }

    internal static bool Matches(CardDefinition card) =>
        IsAlpha(card.Name, card.Id, card.SetCode, card.CollectorNumber)
        && card.PrintedManaCost == "{W}" && card.ManaValue == 0 && card.ManaColors is ["White"]
        && card.OracleText == Text && card.RulesText == Text
        && card.Types is [MagicCardTypes.Creature, "Human Soldier"]
        && card.Stats is { Power: 1, Toughness: 1, Extra.Count: 0 }
        && card.Keywords is [MagicKeywords.Banding] && card.Abilities.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card) && (cost is not { } actual || actual.Value == Price.Value && actual.Colors.SequenceEqual(Price.Colors))
            ? new(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(Price)], [], [], Text)
            : null;
}
