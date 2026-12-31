// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PaidTeamBoostRecipe
{
    private const string EffectText = ": Creatures you control get +1/+1 until end of turn.";
    private const string Suffix = ":paid-team-boost";
    private sealed record Printing(string Edition, string Number, string Subtype, string Cost, int Generic, int Power,
        int Toughness, bool WhiteBoost = true, params string[] Keywords)
    {
        internal string AbilityText => (WhiteBoost ? "{4}{W}" : "{5}") + EffectText;
        internal string OracleText => string.Concat(Keywords.Select(keyword => char.ToUpperInvariant(keyword[0]) + keyword[1..] + "$"))
            + AbilityText;
        internal MagicMana.ManaCost ActivationCost { get; } = WhiteBoost ? new(4, [MagicColors.White]) : new(5, []);
    }

    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Dictionary<string, Printing>(StringComparer.Ordinal)
    {
        ["Cliffside Lookout"] = new("Battle for Zendikar", "20", "Kor Scout Ally", "{W}", 0, 1, 1),
        ["Sea Gate Banneret"] = new("Zendikar Rising", "36", "Kor Warrior", "{W}", 0, 1, 2),
        ["Charismatic Vanguard"] = new("Dominaria United", "10", "Dwarf Soldier", "{2}{W}", 2, 3, 2),
        ["Timid Shieldbearer"] = new("Lorwyn Eclipsed", "39", "Kithkin Soldier", "{1}{W}", 1, 2, 2),
        ["Ambush Paratrooper"] = new("The Brothers' War", "3", "Human Soldier", "{1}{W}", 1, 1, 2,
            false, MagicKeywords.Flash, MagicKeywords.Flying),
        ["Dual-Sun Adepts"] = new("Edge of Eternities", "12", "Human Soldier", "{2}{W}", 2, 2, 2,
            false, MagicKeywords.DoubleStrike),
        ["Water Tribe Captain"] = new("Avatar: The Last Airbender", "41", "Human Soldier Ally", "{2}{W}", 2, 3, 3, false),
    };

    internal static bool Knows(string name) => Printings.ContainsKey(name);

    internal static bool IsActivation(ICardAbility ability) =>
        ability is ActivatedAbility && ability.Id.EndsWith(Suffix, StringComparison.Ordinal);

    internal static string? Source(ICardAbility ability) => IsActivation(ability) ? ability.Id[..^Suffix.Length] : null;

    private static Printing? Match(string name, string id, string? edition, string? number, string? cost,
        IReadOnlyList<string> types, string text) =>
        Printings.TryGetValue(name, out var p) && p.Edition == edition && p.Number == number && p.Cost == cost
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(p.Edition)
        && types is [MagicCardTypes.Creature, var subtype] && subtype == p.Subtype && text == p.OracleText ? p : null;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText) is { } p
        && card.Loyalty is null && card.Power == p.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == p.Toughness.ToString(CultureInfo.InvariantCulture)
        ? new([new ActivatedAbility(card.Id + Suffix, p.AbilityText, [new MagicManaCost(p.ActivationCost)], [],
            [new ModifyControlledCreatureStatsEffect(1, 1)], p.AbilityText)], [], p.Keywords)
        : new([], [card.OracleText], []);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) is { } p
        && card.OracleText == card.RulesText && card.Keywords.Count == p.Keywords.Length
        && p.Keywords.All(card.HasKeyword) && card.ManaValue == p.Generic
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 } && power == p.Power && toughness == p.Toughness
        && IsWhiteCost(pool.GetManaCost(card), p.Generic)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility ability] && ability.Id == card.Id + Suffix && ability.Text == p.AbilityText
        && ability is { IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0,
            Costs: [MagicManaCost cost], Effects: [ModifyControlledCreatureStatsEffect boost] }
        && cost.Cost.Value == p.ActivationCost.Value && cost.Cost.Colors.SequenceEqual(p.ActivationCost.Colors)
        && boost is { Power: 1, Toughness: 1, Filter: ControlledCreatureStatFilter.All, ExcludeOriginal: false, GrantedKeywords.Count: 0 };

    private static bool IsWhiteCost(MagicMana.ManaCost cost, int generic) =>
        cost.Value == generic && cost.Colors is [MagicColors.White];
}
