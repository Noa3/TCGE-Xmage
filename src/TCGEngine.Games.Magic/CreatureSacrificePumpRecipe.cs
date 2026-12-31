// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole creature programs that sacrifice one selected creature for a temporary self-pump.</summary>
internal static class CreatureSacrificePumpRecipe
{
    internal const string Suffix = ":sacrifice_pump";
    private sealed record Program(string Subtype, string PrintedCost, int Generic, int Black, int Base, int ToughnessBonus,
        bool Flying, bool AnotherCreature = false, string? LegacySubtype = null);

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Bloodthrone Vampire"] = new("Vampire", "{1}{B}", 1, 1, 1, 2, false),
        ["Nantuko Husk"] = new("Zombie Insect", "{2}{B}", 2, 1, 2, 2, false),
        ["Fallen Angel"] = new("Angel", "{3}{B}{B}", 3, 2, 3, 1, true),
        ["Phyrexian Ghoul"] = new("Phyrexian Zombie", "{2}{B}", 2, 1, 2, 2, false, LegacySubtype: "Zombie"),
        ["Vampire Aristocrat"] = new("Vampire Rogue Noble", "{2}{B}", 2, 1, 2, 2, false, LegacySubtype: "Vampire Rogue"),
        ["Blood Bairn"] = new("Vampire", "{2}{B}", 2, 1, 2, 2, false, AnotherCreature: true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static string AbilityText(string subject, Program program) =>
        $"Sacrifice {(program.AnotherCreature ? "another" : "a")} creature: {subject} gets +2/+{program.ToughnessBonus} until end of turn.";

    private static bool Matches(string name, Program program, IReadOnlyList<string> types, string? cost, string text, bool allowLegacySubtype = false)
    {
        if (types is not [MagicCardTypes.Creature, var subtype] || cost != program.PrintedCost
            || (subtype != program.Subtype && (!allowLegacySubtype || subtype != program.LegacySubtype))) return false;
        var prefix = program.Flying ? "Flying$" : string.Empty;
        return text == prefix + AbilityText(name, program)
            || ((program.AnotherCreature || program.LegacySubtype is not null) && text == prefix + AbilityText("This creature", program));
    }

    internal static bool HasPrintedProgram(XmageCard card) => Programs.TryGetValue(card.Name, out var program)
        && Matches(card.Name, program, card.Types, card.ManaCost, card.OracleText, allowLegacySubtype: true) && card.Loyalty is null
        && card.Power == program.Base.ToString(System.Globalization.CultureInfo.InvariantCulture) && card.Toughness == card.Power;

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types) =>
        Programs.TryGetValue(card.Name, out var program) && program.LegacySubtype is not null && HasPrintedProgram(card)
            ? [MagicCardTypes.Creature, program.Subtype] : types;

    private static string ActivationText(string oracle, Program program) => program.Flying ? oracle["Flying$".Length..] : oracle;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!HasPrintedProgram(card)) return new([], [card.OracleText], []);
        var program = Programs[card.Name];
        return new([new ActivatedAbility(card.Id + Suffix, $"+2/+{program.ToughnessBonus}", [new SacrificeCreatureActivationCost(program.AnotherCreature)], [],
            [new ModifySourceStatsEffect(2, program.ToughnessBonus)], ActivationText(card.OracleText, program))], [],
            program.Flying ? [MagicKeywords.Flying] : []);
    }

    internal static bool IsPump(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0,
        Costs: [SacrificeCreatureActivationCost],
        Effects: [ModifySourceStatsEffect { Power: 2, Toughness: 1 or 2, DurationText: "until end of turn" }],
    } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal);

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => Programs.TryGetValue(card.Name, out var program)
        && Matches(card.Name, program, card.Types, card.PrintedManaCost, card.OracleText) && card.RulesText == card.OracleText
        && card.Stats.Power == program.Base && card.Stats.Toughness == program.Base && card.Stats.Extra.Count == 0
        && (program.Flying ? card.Keywords is [MagicKeywords.Flying] : card.Keywords.Count == 0)
        && IsPump(ability) && ability.Id == card.Id + Suffix && ability.Text == ActivationText(card.OracleText, program)
        && ability.Costs is [SacrificeCreatureActivationCost cost] && cost.AnotherCreature == program.AnotherCreature
        && ability.Effects is [ModifySourceStatsEffect effect] && effect.Toughness == program.ToughnessBonus;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.ManaValue == program.Generic && CorrectCost(pool.GetManaCost(card), program)
        && card.Costs is [MagicManaCost direct] && CorrectCost(direct.Cost, program)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registered] && CorrectCost(registered.Cost, program)
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility pump] && SupportsSelected(card, pump);

    private static bool CorrectCost(MagicMana.ManaCost cost, Program program) => cost.Value == program.Generic
        && cost.Colors.Count == program.Black && cost.Colors.All(color => color == MagicColors.Black);
}
