// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class LavaDamageRecipe
{
    private const string Axe = "Lava Axe";
    private const string Spike = "Lava Spike";
    private const string SpikeLegacyText = "Lava Spike deals 3 damage to target player.";
    private const string AxeLegacyText = "Lava Axe deals 5 damage to target player.";
    private const string AxeCurrentText = "Lava Axe deals 5 damage to target player or planeswalker.";
    private const string SpikeCurrentText = "Lava Spike deals 3 damage to target player or planeswalker.";
    private static readonly MagicMana.ManaCost AxeCost = new(4, [MagicColors.Red]);
    private static readonly MagicMana.ManaCost SpikeCost = new(0, [MagicColors.Red]);
    private static readonly DamageTargetSpec Target = new() { PlaneswalkersOnly = true };
    private static readonly DamageTargetEffect AxeDamage = new(5);
    private static readonly DamageTargetEffect SpikeDamage = new(3);

    internal static bool Knows(string? name) => name is Axe or Spike;

    private static MagicMana.ManaCost CostOf(string name) => name == Spike ? SpikeCost : AxeCost;
    private static DamageTargetEffect DamageOf(string name) => name == Spike ? SpikeDamage : AxeDamage;
    private static string CurrentTextOf(string name) => name == Spike ? SpikeCurrentText : AxeCurrentText;

    // These are XMage identities, not Scryfall image keys. Portal 142 and Starter 2000 8
    // correspond by name and edition to Scryfall por/137 and s00/31; WPN Gateway 13 is dci/13.
    private static readonly HashSet<(string Set, string Number)> LegacyPrintings =
    [
        ("Beatdown Box Set", "40"), ("Eighth Edition", "197"), ("Magic 2010", "145"),
        ("Magic 2011", "147"), ("Magic 2012", "148"), ("Magic 2014", "143"), ("Magic 2015", "154"),
        ("Ninth Edition", "200"), ("Portal", "142"), ("Portal Second Age", "107"), ("Seventh Edition", "199"),
        ("Starter 1999", "111"), ("Starter 2000", "8"), ("Tenth Edition", "215"), ("Urza's Legacy", "84"),
        ("WPN Gateway", "13")
    ];

    private static bool Matches(string name, string id, string? set, string? number,
        string rarity, IReadOnlyList<string> types, string? cost, string text)
    {
        if (set is null || number is null || id != XmageCard.Slug(name) + "|" + XmageCard.Slug(set)) return false;
        return name switch
        {
            Axe => types is [MagicCardTypes.Sorcery] && cost == "{4}{R}"
                && ((set, number) == ("Core Set 2019", "150") ? text == AxeCurrentText
                    : text == AxeLegacyText && LegacyPrintings.Contains((set, number))),
            Spike => types is [MagicCardTypes.Sorcery, "Arcane"] && cost == "{R}" && rarity == "C"
                && text == SpikeLegacyText && (set, number) is ("Champions of Kamigawa", "178") or ("Modern Masters", "121"),
            _ => false,
        };
    }

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Rarity, card.Types, card.ManaCost, card.OracleText)
            ? new([], [], []) : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card) => card.RulesText == card.OracleText
        && card.ManaValue == CostOf(card.Name).Value && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Rarity, card.Types, card.PrintedManaCost, card.OracleText);

    // Keep the imported wording on the definition; the executable spell uses current Oracle.
    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(CostOf(card.Name))], [Target],
            [DamageOf(card.Name)], CurrentTextOf(card.Name))
        : null;

    internal static bool IsProgram(ICardAbility ability) => ability.Targets is [var target] && ReferenceEquals(target, Target)
        && ability.Effects is [var effect] && (ReferenceEquals(effect, AxeDamage) || ReferenceEquals(effect, SpikeDamage));

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost price] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == CurrentTextOf(card.Name) && IsProgram(spell)
        && ReferenceEquals(spell.Effects[0], DamageOf(card.Name))
        && pool.GetTargetSpecs(card) is [var registeredTarget] && ReferenceEquals(registeredTarget, Target)
        && SameCost(price.Cost, CostOf(card.Name)) && SameCost(pool.GetManaCost(card), CostOf(card.Name));

    private static bool SameCost(MagicMana.ManaCost cost, MagicMana.ManaCost expected) =>
        cost.Value == expected.Value && cost.Colors.SequenceEqual(expected.Colors);
}
