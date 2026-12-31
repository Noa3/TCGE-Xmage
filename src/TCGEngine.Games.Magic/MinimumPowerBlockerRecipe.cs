// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class MinimumPowerBlockerRecipe
{
    internal const int MinimumForbiddenPower = 2;
    private const string Clause = " can't block creatures with power 2 or greater.";
    private static readonly MagicColors[] Red = [MagicColors.Red];

    private sealed record Program(int Power, string PrintedCost, int Generic, (string Set, string Number)[] Printings)
    {
        internal MagicMana.ManaCost Price { get; } = new(Generic, Red);

        internal bool Matches(string name, string id, string set, string number, string? cost,
            IReadOnlyList<string> types, string text) => Printings.Contains((set, number))
            && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            && cost == PrintedCost && types is [MagicCardTypes.Creature, "Orc"]
            && (text == name + Clause || text == "This creature" + Clause);
    }

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        // Use the bundled collector numbers, including the verified legacy rows documented in
        // docs/research/MINIMUM_BLOCK_POWER_LEGACY.md; they are not Scryfall selectors.
        ["Brassclaw Orcs"] = new(3, "{2}{R}", 2,
            [("Fifth Edition", "213"), ("Masters Edition II", "119"), ("Fallen Empires", "100")]),
        ["Ironclaw Orcs"] = new(2, "{1}{R}", 1,
            [("Fifth Edition", "245"), ("Masters Edition II", "132"), ("Unlimited Edition", "160"),
             ("Fourth Edition", "224"), ("Limited Edition Alpha", "160"), ("Limited Edition Beta", "161")]),
    };

    internal static bool KnowsEdition(string name, string set) => Programs.TryGetValue(name, out var program)
        && program.Printings.Any(printing => printing.Set == set);

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Programs.TryGetValue(card.Name, out var program) && card.Loyalty is null
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture) && card.Toughness == "2"
        && card.Rules is [var rule] && rule == card.OracleText
        && program.Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static MagicMana.ManaCost? VerifiedPrice(CardDefinition card) =>
        Programs.TryGetValue(card.Name, out var program) && card.Stats is { Toughness: 2, Extra.Count: 0 } stats
        && stats.Power == program.Power && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.RulesText == card.OracleText && card.ManaValue == program.Generic && card.ManaColors is ["Red"]
        && card.Costs is [MagicManaCost { Cost: var legacy }]
        && legacy.Value == program.Generic - 1 && legacy.Colors is [MagicColors.Red]
        && program.Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
            ? program.Price : null;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost)
    {
        if (VerifiedPrice(card) is not { } price
            || cost is { } actual && (actual.Value != price.Value || actual.Colors is not [MagicColors.Red])) return null;
        return new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(price)],
            [], [new MinimumPowerBlockerRestriction()], card.OracleText);
    }
}

// A printed restriction, not an effect stamped on the creature at spell resolution.
internal sealed class MinimumPowerBlockerRestriction : EffectComponent
{
    public override string Id => "cannot-block-power>=2";
    public override string Describe() => "can't block creatures with power 2 or greater";
    public override void Resolve(EffectContext ctx) { }
}
