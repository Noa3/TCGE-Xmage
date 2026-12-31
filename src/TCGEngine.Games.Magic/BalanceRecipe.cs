// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BalanceRecipe
{
    internal const string Printing = "balance|limited-edition-alpha"; // Physical LEA #3, bundled XMage slot 187.
    internal const string Text = "Each player chooses a number of lands they control equal to the number of lands controlled by the player who controls the fewest, then sacrifices the rest. Players discard cards and sacrifice creatures the same way.";
    private static readonly MagicMana.ManaCost Price = new(1, Array.AsReadOnly(new[] { MagicColors.White }));
    internal sealed class Instruction : IEffect
    {
        public string Id => "balance:lands_hands_creatures";
        public string Describe() => Text;
    }
    private static bool HasPrice(MagicMana.ManaCost cost) => cost.Value == 1 && cost.Colors is [MagicColors.White];
    private static bool ExactTuple(string id, string name, string? set, string? collector, string? rarity, string? price,
        string text, IReadOnlyList<string> types) => id == Printing && name == "Balance" && set == "Limited Edition Alpha"
        && collector == "187" && rarity == "R" && price == "{1}{W}" && text == Text && types is [MagicCardTypes.Sorcery];
    internal static bool HasPrintedProgram(XmageCard card) => ExactTuple(card.Id, card.Name, card.SetName, card.CollectorNumber,
        card.Rarity, card.ManaCost, card.OracleText, card.Types) && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null;
    internal static bool Matches(CardDefinition card) => ExactTuple(card.Id, card.Name, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.OracleText, card.Types) && card.ManaValue == 1
        && card.ManaColors is ["White" or "W"] && card.RulesText == Text && card.Costs is [MagicManaCost mana] && HasPrice(mana.Cost)
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && !card.Extra.ContainsKey("printedPower") && !card.Extra.ContainsKey("printedToughness");
    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(Printing + ":spell", "Cast Balance", [new MagicManaCost(Price)], [], [new Instruction()], Text) : null;
    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0,
        Costs: [MagicManaCost mana], Targets.Count: 0, Effects: [Instruction] } && ability.Id == Printing + ":spell" && ability.Text == Text && HasPrice(mana.Cost);
    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && IsProgram(pool.SpellEntryOf(card.Id))
        && HasPrice(pool.GetManaCost(card)) && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0;
}
