// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class LowPowerBlockerCreatureRecipe
{
    private sealed record Printing(string Set, string Number, string Subtype, int Power, int Toughness, string Cost,
        int Generic, params MagicColors[] Colors)
    {
        internal MagicMana.ManaCost Price { get; } = new(Generic, Colors);
        internal string[] ColorNames { get; } = Colors.Select(color => color.ToString()).ToArray();
    }

    private const string Clause = " can't be blocked by creatures with power 2 or less.";
    private static readonly Dictionary<string, Printing> Printings = new(StringComparer.Ordinal)
    {
        ["Outland Boar"] = new("Aether Revolt", "132", "Boar", 4, 4, "{2}{R}{G}", 2, MagicColors.Red, MagicColors.Green),
        ["Giltgrove Stalker"] = new("Rivals of Ixalan", "131", "Merfolk Warrior", 2, 1, "{1}{G}", 1, MagicColors.Green),
        ["Steel Leaf Champion"] = new("Dominaria", "182", "Elf Knight", 5, 4, "{G}{G}{G}", 0,
            MagicColors.Green, MagicColors.Green, MagicColors.Green),
        ["Enraged Ceratok"] = new("Ravnica Allegiance", "125", "Rhino", 4, 4, "{2}{G}{G}", 2, MagicColors.Green, MagicColors.Green),
        ["Arlinn's Wolf"] = new("War of the Spark", "151", "Wolf", 3, 2, "{2}{G}", 2, MagicColors.Green),
    };

    internal static bool Knows(string name) => Printings.ContainsKey(name);

    private static bool Matches(Printing printing, string name, string id, string? set, string? number,
        string? price, IReadOnlyList<string> types, string text) =>
        set == printing.Set && number == printing.Number && price == printing.Cost
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(printing.Set)
        && types is [MagicCardTypes.Creature, var subtype] && subtype == printing.Subtype
        && (text == name + Clause || text == "This creature" + Clause);

    private static bool MatchesSource(XmageCard card, out Printing printing) =>
        Printings.TryGetValue(card.Name, out printing!) && card.Loyalty is null
        && Matches(printing, card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Rules is [var rule] && rule == card.OracleText;

    // The pinned XMage Outland Boar row reports 3/3; Aether Revolt #132 is 4/4. Keep the raw row and ID.
    internal static (string Power, string Toughness) ReadStats(XmageCard card, (string Power, string Toughness) stats) =>
        (card.Name, card.Power, card.Toughness) == ("Outland Boar", "3", "3") && MatchesSource(card, out _)
            ? ("4", "4") : stats;

    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var (power, toughness) = ReadStats(card, (card.Power, card.Toughness));
        return MatchesSource(card, out var printing) && power == printing.Power.ToString(CultureInfo.InvariantCulture)
            && toughness == printing.Toughness.ToString(CultureInfo.InvariantCulture)
            ? new([], [], []) : new([], [card.OracleText], []);
    }

    internal static MagicMana.ManaCost? VerifiedPrice(CardDefinition card) =>
        Printings.TryGetValue(card.Name, out var printing)
        && Matches(printing, card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == card.OracleText && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.Stats.Power == printing.Power && card.Stats.Toughness == printing.Toughness && card.Stats.Extra.Count == 0
        && card.ManaValue == printing.Generic && card.ManaColors.SequenceEqual(printing.ColorNames)
        && card.Costs is [MagicManaCost cost] && cost.Cost.Value == Math.Max(0, printing.Generic - printing.Colors.Length)
        && cost.Cost.Colors.SequenceEqual(printing.Colors)
        ? printing.Price : null;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost)
    {
        if (VerifiedPrice(card) is not { } price
            || (cost is { } actual && (actual.Value != price.Value || !actual.Colors.SequenceEqual(price.Colors))))
            return null;
        return new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(price)],
            [], [new LowPowerBlockerRestriction()], card.OracleText);
    }
}

// The creature spell adds no effect to combat on resolution. The live declaration validator reads the restriction.
internal sealed class LowPowerBlockerRestriction : EffectComponent
{
    internal const int MaximumForbiddenPower = 2;
    public override string Id => "cannot-be-blocked-by-power-two-or-less";
    public override string Describe() => "can't be blocked by creatures with power 2 or less";
    public override void Resolve(EffectContext ctx) { }
}
