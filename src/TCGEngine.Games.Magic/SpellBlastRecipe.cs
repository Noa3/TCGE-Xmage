// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SpellBlastRecipe
{
    internal const string Name = "Spell Blast";
    private const string Cost = "{X}{U}";
    private const string Text = "Counter target spell with converted mana cost X.";
    private const string Reminder = " (For example, if that spell's mana cost is {3}{U}{U}, X is 5.)";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Blue]);
    internal static readonly StackTargetSpec Target = new("target spell with mana value X",
        (state, entry) => MagicRules.StackSpellManaValue(state, entry) is >= 0 and <= int.MaxValue);

    private static readonly IReadOnlyDictionary<string, (string Slot, string Rarity, bool Reminder)> Printings =
        new Dictionary<string, (string, string, bool)>(StringComparer.Ordinal)
        {
            ["Limited Edition Alpha"] = ("80", "C", false), ["Limited Edition Beta"] = ("80", "C", true),
            ["Unlimited Edition"] = ("80", "C", false), ["Revised Edition"] = ("82", "C", false),
            ["Fourth Edition"] = ("103", "C", false), ["Fifth Edition"] = ("126", "C", false),
            ["Classic Sixth Edition"] = ("100", "C", false), ["Tempest"] = ("89", "C", false),
            ["Tempest Remastered"] = ("69", "C", false), ["Magic 2014"] = ("72", "U", true),
        };

    internal static bool IsCandidate(string name, string edition) => name == Name && Printings.ContainsKey(edition);
    private static bool Matches(string name, string edition, string id, string slot, string rarity, string? cost,
        string text, IReadOnlyList<string> types) => IsCandidate(name, edition) && Printings[edition] is var row
        && id == "spell-blast|" + XmageCard.Slug(edition) && slot == row.Slot && rarity == row.Rarity
        && cost == Cost && text == (row.Reminder ? Text + Reminder : Text) && types is [MagicCardTypes.Instant];

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) =>
        Matches(card.Name, card.SetName, card.Id, card.CollectorNumber, card.Rarity, card.ManaCost, card.OracleText, card.Types)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null ? new([], [], [])
        : new([], card.OracleText.Length == 0 ? [] : [card.OracleText], []);

    internal static bool Matches(CardDefinition card) =>
        Matches(card.Name, card.SetCode, card.Id, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.OracleText, card.Types)
        && card.RulesText == card.OracleText && card.ManaValue == 0 && card.ManaColors is ["Blue"]
        && card.Keywords.Count == 0 && card.Abilities.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [Target], [new CounterTargetSpellEffect()], card.OracleText)
        : null;

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
        { Targets: [var target], Effects: [CounterTargetSpellEffect { Slot: 0 }],
            Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Blue] } }], IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 }
        && ReferenceEquals(target, Target);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetManaCost(card) is { Value: 0, Colors: [MagicColors.Blue] } && pool.GetTiming(card) == CardTiming.Instant
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, Target)
        && pool.SpellEntryOf(card.Id) is { } spell && IsProgram(spell) && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0;
}
