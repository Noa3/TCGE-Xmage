// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Torment Tainted-land cycle: one unconditional and one Swamp-restricted mana ability.</summary>
internal static class TaintedLandRecipe
{
    private const string ColorlessSuffix = ":tap_mana";
    private const string ColoredSuffix = ":tap_tainted_mana";
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Colors =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Tainted Field"] = (MagicColors.White, MagicColors.Black),
            ["Tainted Isle"] = (MagicColors.Blue, MagicColors.Black),
            ["Tainted Peak"] = (MagicColors.Black, MagicColors.Red),
            ["Tainted Wood"] = (MagicColors.Black, MagicColors.Green),
        };

    private sealed class ControlsSwamp : ICondition
    {
        public bool IsMet(EffectContext context) =>
            MagicRules.CountCurrentLands(context.State, context.Controller, MagicBasicLands.Swamp) != 0;
        public string Describe() => "you control a Swamp";
    }

    internal static bool Knows(string name) => Colors.ContainsKey(name);

    private static bool TryRead(string name, IReadOnlyList<string> types, string text,
        out (MagicColors First, MagicColors Second) colors, out string colorless, out string colored)
    {
        colorless = colored = string.Empty;
        if (!Colors.TryGetValue(name, out colors) || types is not [MagicCardTypes.Land]) return false;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields is not ["{T}: Add {C}." or "{tap}: Add {C}.", var coloredField]) return false;
        var mana = $": Add {{{colors.First.Letter()}}} or {{{colors.Second.Letter()}}}.";
        var full = mana + " Activate only if you control a Swamp.";
        var legacy = mana + " Activate this ability only if you control a Swamp.";
        if (coloredField != "{T}" + full && coloredField != "{T}" + legacy && coloredField != "{tap}" + legacy)
            return false;
        colorless = fields[0];
        colored = coloredField;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var colors, out var colorless, out var colored))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ColorlessSuffix, "Add {C}", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], colorless, isManaAbility: true),
            new ActivatedAbility(card.Id + ColoredSuffix, "Add mana", [new TapCost()], [],
                [new AddManaOfEitherEffect(colors.First, colors.Second)], colored,
                activation: [new ControlsSwamp()], isManaAbility: true)
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
        && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText
        && TryRead(definition.Name, definition.Types, definition.OracleText, out var colors, out var colorless, out var colored)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility free, ActivatedAbility restricted]
        && IsTapMana(free, definition.Id + ColorlessSuffix, colorless)
        && IsTapMana(restricted, definition.Id + ColoredSuffix, colored)
        && free.Activation.Count == 0 && restricted.Activation is [ControlsSwamp]
        && free.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
        && restricted.Effects is [AddManaOfEitherEffect either]
        && either.First == colors.First && either.Second == colors.Second;

    private static bool IsTapMana(ActivatedAbility ability, string id, string text) =>
        ability.Id == id && ability.Text == text && ability.IsManaAbility && ability.CanActivateOnSelf
        && ability.Costs is [TapCost] && ability.Targets.Count == 0;
}
