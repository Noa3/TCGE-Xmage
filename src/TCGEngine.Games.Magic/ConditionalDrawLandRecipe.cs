// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Colorless lands with separate draw abilities restricted only at announcement.</summary>
internal static class ConditionalDrawLandRecipe
{
    private const string Library = "Library of Alexandria";
    private const string Wreckage = "Sea Gate Wreckage";
    private const string Enclave = "Bonders' Enclave";
    private const string DrawSuffix = ":conditional_draw";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];

    private sealed record Program(string ManaPrefix, int Generic, bool ExplicitColorless, string RestrictionText, ICondition Restriction);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        [Library] = new("", 0, false, "you have exactly seven cards in hand.", new ExactHandCount(7)),
        [Wreckage] = new("{2}{C}, ", 2, true, "you have no cards in hand.", new ExactHandCount(0)),
        [Enclave] = new("{3}, ", 3, false, "you control a creature with power 4 or greater.", new ControlledCreaturePower(4)),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string[]? ReadFields(string name, string text, Program program)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2 || !TapSymbols.Any(tap => fields[0] == $"{tap}: Add {{C}}."
            || name == Wreckage && fields[0] == $"{tap}: Add {{C}}. ({{C}} represents colorless mana.)")) return null;
        foreach (var tap in TapSymbols)
        {
            var header = $"{program.ManaPrefix}{tap}: Draw a card. Activate ";
            if (fields[1] == header + "only if " + program.RestrictionText
                || fields[1] == header + "this ability only if " + program.RestrictionText) return fields;
        }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadFields(card.Name, card.OracleText, program) is not { } fields) return new([], [card.OracleText], []);
        ICost[] costs = program.Generic == 0 ? [new TapCost()]
            : [new MagicManaCost(new MagicMana.ManaCost(program.Generic, program.ExplicitColorless ? [MagicColors.Colorless] : [])), new TapCost()];
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + DrawSuffix, "Draw a card", costs, [], [new DrawCardsEffect(1)], fields[1],
                activation: [program.Restriction]),
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.PrintedManaCost != string.Empty || card.ManaValue != 0 || card.Costs.Count != 0
            || card.ManaColors.Count != 0 || card.Keywords.Count != 0 || card.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 }
            || card.RulesText != card.OracleText || MagicCardPool.StaticEffectsOf(card).Count != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.CostsEntryOf(card.Id).Count != 0 || pool.TargetsEntryOf(card.Id).Count != 0 || pool.SpellEntryOf(card.Id) is not null
            || ReadFields(card.Name, card.OracleText, program) is not { } fields
            || pool.GetAbilities(card) is not [ActivatedAbility mana, ActivatedAbility draw]) return false;
        return mana.Id == card.Id + ":tap_mana" && mana.Text == fields[0]
            && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
                Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
            && draw.Id == card.Id + DrawSuffix && draw.Text == fields[1] && !draw.IsManaAbility && draw.CanActivateOnSelf
            && draw.Targets.Count == 0 && draw.Activation is [var restriction] && Equals(program.Restriction, restriction)
            && (program.Generic == 0 ? draw.Costs is [TapCost]
                : draw.Costs is [MagicManaCost manaCost, TapCost] && manaCost.Cost.Value == program.Generic
                    && (program.ExplicitColorless ? manaCost.Cost.Colors is [MagicColors.Colorless] : manaCost.Cost.Colors.Count == 0))
            && draw.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }];
    }

    private sealed record ExactHandCount(int Count) : ICondition
    {
        public bool IsMet(EffectContext context) => context.State.Zone(ZoneId.Of(ZoneKind.Hand, context.Controller)).Count == Count;
        public string Describe() => Count == 0 ? "you have no cards in hand" : $"you have exactly {Count} cards in hand";
    }

    private sealed record ControlledCreaturePower(int Minimum) : ICondition
    {
        public bool IsMet(EffectContext context) => context.State.Battlefields.Any(card => card.Controller == context.Controller
            && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
            && MagicRules.PowerOf(context.State, card) >= Minimum);
        public string Describe() => $"you control a creature with power {Minimum} or greater";
    }
}
