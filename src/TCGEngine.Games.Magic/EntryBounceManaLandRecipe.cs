// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete tapped-entry, mandatory land-return, and fixed two-mana programs.</summary>
internal static class EntryBounceManaLandRecipe
{
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Programs =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Azorius Chancery"] = (MagicColors.White, MagicColors.Blue),
            ["Boros Garrison"] = (MagicColors.Red, MagicColors.White),
            ["Dimir Aqueduct"] = (MagicColors.Blue, MagicColors.Black),
            ["Golgari Rot Farm"] = (MagicColors.Black, MagicColors.Green),
            ["Gruul Turf"] = (MagicColors.Red, MagicColors.Green),
            ["Guildless Commons"] = (MagicColors.Colorless, MagicColors.Colorless),
            ["Izzet Boilerworks"] = (MagicColors.Blue, MagicColors.Red),
            ["Orzhov Basilica"] = (MagicColors.White, MagicColors.Black),
            ["Rakdos Carnarium"] = (MagicColors.Black, MagicColors.Red),
            ["Selesnya Sanctuary"] = (MagicColors.Green, MagicColors.White),
            ["Simic Growth Chamber"] = (MagicColors.Green, MagicColors.Blue),
        };
    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool MatchesText(string name, string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (!Programs.TryGetValue(name, out var mana) || fields.Length != 3
            || !LandEntryRules.IsTappedClause(name, [MagicCardTypes.Land], fields[0])) return false;
        const string instruction = ", return a land you control to its owner's hand.";
        if (fields[1] != $"When {name} enters the battlefield" + instruction
            && fields[1] != $"When {name} enters" + instruction
            && fields[1] != "When this land enters" + instruction) return false;
        var printedMana = $": Add {{{mana.First.Letter()}}}{{{mana.Second.Letter()}}}.";
        return fields[2] == "{T}" + printedMana || fields[2] == "{tap}" + printedMana;
    }

    private static bool Matches(CardDefinition definition, out string[] fields)
    {
        fields = [];
        return definition.PrintedManaCost == string.Empty && definition.Types.SequenceEqual(new[] { MagicCardTypes.Land })
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && definition.Keywords.Count == 0 && definition.RulesText == definition.OracleText
            && MatchesText(definition.Name, definition.OracleText, out fields);
    }

    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (card.ManaCost != string.Empty || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land })
            || card.Power != string.Empty || card.Toughness != string.Empty || !MatchesText(card.Name, text, out var fields))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        var colors = Programs[card.Name];
        IEffect[] mana = colors.First == colors.Second ? [new AddManaEffect(colors.First, 2)]
            : [new AddManaEffect(colors.First), new AddManaEffect(colors.Second)];
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [], mana, fields[2], isManaAbility: true),
            new TriggeredAbility(card.Id + ":event0", fields[1][..fields[1].IndexOf(',')], TriggerType.OnEnterBattlefield,
                [], [], [new EntryLandReturnEffect()], fields[1])
        ], [], []);
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Matches(definition, out var fields)
        && ability.Id == definition.Id + ":event0" && ability.Name == fields[1][..fields[1].IndexOf(',')] && ability.Text == fields[1]
        && ability.Trigger == TriggerType.OnEnterBattlefield && ability.NeedsOnBattlefield && ability.Step.Length == 0
        && ability.Conditions.Count == 0 && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Effects is [EntryLandReturnEffect];

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (!Matches(definition, out var fields) || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0
            || pool.GetAbilities(definition) is not [ActivatedAbility mana, TriggeredAbility entry]) return false;
        var colors = Programs[definition.Name];
        var exactMana = colors.First == colors.Second
            ? mana.Effects is [AddManaEffect { Amount: 2 } both] && both.Color == colors.First
            : mana.Effects is [AddManaEffect { Amount: 1 } first, AddManaEffect { Amount: 1 } second]
                && first.Color == colors.First && second.Color == colors.Second;
        return exactMana && mana.Id == definition.Id + ":tap_mana" && mana.Text == fields[2] && mana.IsManaAbility
            && mana.Targets.Count == 0 && mana.Activation.Count == 0 && mana.Costs is [TapCost] && Supports(definition, entry);
    }
}
