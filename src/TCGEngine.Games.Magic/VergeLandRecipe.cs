// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Verge lands have two separate fixed-color mana abilities, one with a live type requirement.</summary>
internal static class VergeLandRecipe
{
    private const string FreeSuffix = ":tap_mana", RestrictedSuffix = ":tap_verge_mana";
    private sealed record Program(MagicColors Free, MagicColors Restricted, string FirstType, string SecondType)
    {
        internal string FreeText => ManaLine(Free);
        internal string Restriction => $"you control {WithArticle(FirstType)} or {WithArticle(SecondType)}";
        internal string RestrictedText => $"{ManaLine(Restricted)} Activate only if {Restriction}.";
    }

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Blazemire Verge"] = new(MagicColors.Black, MagicColors.Red, MagicBasicLands.Swamp, MagicBasicLands.Mountain),
        ["Floodfarm Verge"] = new(MagicColors.White, MagicColors.Blue, MagicBasicLands.Plains, MagicBasicLands.Island),
        ["Gloomlake Verge"] = new(MagicColors.Blue, MagicColors.Black, MagicBasicLands.Island, MagicBasicLands.Swamp),
        ["Hushwood Verge"] = new(MagicColors.Green, MagicColors.White, MagicBasicLands.Forest, MagicBasicLands.Plains),
        ["Thornspire Verge"] = new(MagicColors.Red, MagicColors.Green, MagicBasicLands.Mountain, MagicBasicLands.Forest),
        ["Bleachbone Verge"] = new(MagicColors.Black, MagicColors.White, MagicBasicLands.Plains, MagicBasicLands.Swamp),
        ["Riverpyre Verge"] = new(MagicColors.Red, MagicColors.Blue, MagicBasicLands.Island, MagicBasicLands.Mountain),
        ["Sunbillow Verge"] = new(MagicColors.White, MagicColors.Red, MagicBasicLands.Mountain, MagicBasicLands.Plains),
        ["Wastewood Verge"] = new(MagicColors.Green, MagicColors.Black, MagicBasicLands.Swamp, MagicBasicLands.Forest),
        ["Willowrush Verge"] = new(MagicColors.Blue, MagicColors.Green, MagicBasicLands.Forest, MagicBasicLands.Island),
    };

    private sealed class ControlsEitherType(Program program) : ICondition
    {
        internal Program Requirement => program;
        public bool IsMet(EffectContext context) => MagicRules.CountCurrentLands(context.State, context.Controller, program.FirstType) != 0
            || MagicRules.CountCurrentLands(context.State, context.Controller, program.SecondType) != 0;
        public string Describe() => program.Restriction;
    }

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string WithArticle(string type) => (type == MagicBasicLands.Island ? "an " : "a ") + type;
    private static string ManaName(MagicColors color) => $"Add {{{color.Letter()}}}";
    private static string ManaLine(MagicColors color) => "{T}: " + ManaName(color) + ".";

    private static Program? Match(string name, IReadOnlyList<string> types, string text) =>
        types is [MagicCardTypes.Land] && Programs.TryGetValue(name, out var program)
        && text.Split('$', StringSplitOptions.TrimEntries) is [var free, var restricted]
        && free == program.FreeText && restricted == program.RestrictedText ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || Match(card.Name, card.Types, card.OracleText) is not { } program) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + FreeSuffix, ManaName(program.Free), [new TapCost()], [],
                [new AddManaEffect(program.Free)], program.FreeText, isManaAbility: true),
            new ActivatedAbility(card.Id + RestrictedSuffix, ManaName(program.Restricted), [new TapCost()], [],
                [new AddManaEffect(program.Restricted)], program.RestrictedText, activation: [new ControlsEitherType(program)], isManaAbility: true)
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
        && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText && Match(definition.Name, definition.Types, definition.OracleText) is { } program
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility free, ActivatedAbility restricted]
        && IsTapMana(free, definition.Id + FreeSuffix, program.FreeText, program.Free) && free.Activation.Count == 0
        && IsTapMana(restricted, definition.Id + RestrictedSuffix, program.RestrictedText, program.Restricted)
        && restricted.Activation is [ControlsEitherType condition] && condition.Requirement == program;

    private static bool IsTapMana(ActivatedAbility ability, string id, string text, MagicColors color) =>
        ability.Id == id && ability.Text == text && ability.IsManaAbility && ability.CanActivateOnSelf
        && ability.Costs is [TapCost] && ability.Targets.Count == 0
        && ability.Effects is [AddManaEffect { Amount: 1 } effect] && effect.Color == color;
}
