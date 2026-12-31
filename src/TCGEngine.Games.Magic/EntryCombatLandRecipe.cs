// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Single-color lands with a mandatory effect for one target creature on qualifying entry.</summary>
internal static class EntryCombatLandRecipe
{
    private const string Suffix = ":entry_creature_combat_bonus";
    private const string Duration = "until end of turn";
    private sealed record Program(MagicColors Color, string Symbol, int Power, int Toughness, string Body, string? Keyword = null);
    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Teetering Peaks"] = new(MagicColors.Red, "{R}", 2, 0, "gets +2/+0"),
        ["Turntimber Grove"] = new(MagicColors.Green, "{G}", 1, 1, "gets +1/+1"),
        ["Looming Spires"] = new(MagicColors.Red, "{R}", 1, 1, "gets +1/+1 and gains first strike", MagicKeywords.FirstStrike),
        ["Sandstone Bridge"] = new(MagicColors.White, "{W}", 1, 1, "gets +1/+1 and gains vigilance", MagicKeywords.Vigilance),
    };

    internal static bool Knows(string name) => name == IdyllicGrangeRecipe.Name || UntappedGraveyardTopLandRecipe.Knows(name)
        || Programs.ContainsKey(name);

    private static string[]? ReadFields(string name, string oracle, Program program)
    {
        var fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        var body = $"target creature {program.Body} {Duration}.";
        return fields.Length == 3 && LandEntryRules.IsTappedClause(name, [MagicCardTypes.Land], fields[0])
            && (fields[1] == $"When {name} enters the battlefield, {body}" || fields[1] == $"When this land enters, {body}")
            && (fields[2] == $"{{T}}: Add {program.Symbol}." || fields[2] == $"{{tap}}: Add {program.Symbol}.") ? fields : null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name == IdyllicGrangeRecipe.Name) return IdyllicGrangeRecipe.Read(card);
        if (UntappedGraveyardTopLandRecipe.Knows(card.Name)) return UntappedGraveyardTopLandRecipe.Read(card);
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadFields(card.Name, card.OracleText, program) is not { } fields) return new([], [card.OracleText], []);
        var stats = new ModifyStatsEffect(program.Power, program.Toughness, Duration);
        IEffect[] effects = program.Keyword is { } keyword
            ? [stats, new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword)] : [stats];
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(program.Color)], fields[2], isManaAbility: true),
            new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield,
                [], [MagicTargets.Creature], effects, fields[1]),
        ], [], []);
    }

    internal static bool IsTrigger(TriggeredAbility ability) => IdyllicGrangeRecipe.IsTrigger(ability)
        || Programs.TryGetValue(ability.Name, out var program)
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Step.Length == 0 && ability.Conditions.Count == 0 && ability.Costs.Count == 0
        && ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && ability.Effects.FirstOrDefault() is ModifyStatsEffect { DurationText: Duration } stats
        && stats.Power == program.Power && stats.Toughness == program.Toughness
        && (program.Keyword is null ? ability.Effects.Count == 1
            : ability.Effects is [ModifyStatsEffect, GrantKeywordUntilEndOfTurnEffect { Subject: KeywordGrantSubject.Target,
                TargetSlot: 0, Keywords: [var keyword] }] && keyword == program.Keyword);

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => card.Name == IdyllicGrangeRecipe.Name
        ? IdyllicGrangeRecipe.Supports(card, ability) : Programs.TryGetValue(card.Name, out var program)
        && card.Types is [MagicCardTypes.Land] && card.PrintedManaCost == string.Empty && card.ManaValue == 0
        && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.OracleText == card.RulesText
        && ReadFields(card.Name, card.OracleText, program) is { } fields && IsTrigger(ability)
        && ability.Name == card.Name && ability.Id == card.Id + Suffix && ability.Text == fields[1];

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.Name == IdyllicGrangeRecipe.Name
        ? IdyllicGrangeRecipe.Accept(pool, card) : UntappedGraveyardTopLandRecipe.Knows(card.Name)
        ? UntappedGraveyardTopLandRecipe.Accept(pool, card) : Programs.TryGetValue(card.Name, out var program)
        && pool.GetAbilities(card) is [ActivatedAbility mana, TriggeredAbility trigger] && Supports(card, trigger)
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && ReadFields(card.Name, card.OracleText, program) is { } fields && mana.Id == card.Id + ":tap_mana" && mana.Text == fields[2]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Amount: 1 } add] } && add.Color == program.Color;
}
