// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete plain tapped scry-one lands, including their one- or two-color tap mana.</summary>
internal static class EntryScryManaLandRecipe
{
    private static readonly IReadOnlyDictionary<string, MagicColors[]> Programs = new Dictionary<string, MagicColors[]>(StringComparer.Ordinal)
    {
        ["New Benalia"] = [MagicColors.White],
        ["Temple of Abandon"] = [MagicColors.Red, MagicColors.Green],
        ["Temple of Deceit"] = [MagicColors.Blue, MagicColors.Black],
        ["Temple of Enlightenment"] = [MagicColors.White, MagicColors.Blue],
        ["Temple of Epiphany"] = [MagicColors.Blue, MagicColors.Red],
        ["Temple of Malady"] = [MagicColors.Black, MagicColors.Green],
        ["Temple of Malice"] = [MagicColors.Black, MagicColors.Red],
        ["Temple of Mystery"] = [MagicColors.Green, MagicColors.Blue],
        ["Temple of Plenty"] = [MagicColors.Green, MagicColors.White],
        ["Temple of Silence"] = [MagicColors.White, MagicColors.Black],
        ["Temple of Triumph"] = [MagicColors.Red, MagicColors.White],
    };
    private static readonly string[] Reminders = [
        "",
        " (Look at the top card of your library. You may put that card on the bottom of your library.)",
        " (To scry 1, look at the top card of your library, then you may put that card on the bottom of your library.)",
        " (Look at the top card of your library. You may put that card on the bottom.)"
    ];
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static bool MatchesText(string name, string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (!Programs.TryGetValue(name, out var colors) || fields.Length != 3
            || !LandEntryRules.IsTappedClause(name, [MagicCardTypes.Land], fields[0])) return false;
        var entry = fields[1];
        var matched = Reminders.Any(reminder => entry == $"When {name} enters the battlefield, scry 1." + reminder
            || entry == $"When {name} enters, scry 1." + reminder || entry == "When this land enters, scry 1." + reminder);
        var mana = colors.Length == 1 ? $": Add {{{colors[0].Letter()}}}."
            : $": Add {{{colors[0].Letter()}}} or {{{colors[1].Letter()}}}.";
        return matched && (fields[2] == "{T}" + mana || fields[2] == "{tap}" + mana);
    }
    private static bool Matches(CardDefinition definition, out string[] fields)
    {
        fields = [];
        return definition.PrintedManaCost == string.Empty && definition.Types.SequenceEqual(new[] { MagicCardTypes.Land })
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && definition.Keywords.Count == 0 && definition.RulesText == definition.OracleText
            && MatchesText(definition.Name, definition.OracleText, out fields);
    }
    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost != string.Empty || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land })
            || card.Power != string.Empty || card.Toughness != string.Empty || !MatchesText(card.Name, card.OracleText, out var fields))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        var colors = Programs[card.Name];
        IEffect mana = colors.Length == 1 ? new AddManaEffect(colors[0]) : new AddManaOfEitherEffect(colors[0], colors[1]);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [], [mana], fields[2], isManaAbility: true),
            new TriggeredAbility(card.Id + ":event0", fields[1][..fields[1].IndexOf(',')], TriggerType.OnEnterBattlefield,
                [], [], [new EntryScryEffect(1)], fields[1])
        ], [], []);
    }
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Matches(definition, out var fields)
        && ability.Id == definition.Id + ":event0" && ability.Name == fields[1][..fields[1].IndexOf(',')] && ability.Text == fields[1]
        && ability.Trigger == TriggerType.OnEnterBattlefield && ability.NeedsOnBattlefield && ability.Step.Length == 0
        && ability.Conditions.Count == 0 && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Effects is [EntryScryEffect { Count: 1 }];
    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (!Matches(definition, out var fields) || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0
            || pool.GetAbilities(definition) is not [ActivatedAbility mana, TriggeredAbility scry]) return false;
        var colors = Programs[definition.Name];
        var exactMana = colors.Length == 1
            ? mana.Effects is [AddManaEffect single] && single.Color == colors[0] && single.Amount == 1
            : mana.Effects is [AddManaOfEitherEffect pair] && pair.First == colors[0] && pair.Second == colors[1];
        return exactMana && mana.Id == definition.Id + ":tap_mana" && mana.Text == fields[2] && mana.IsManaAbility
            && mana.Targets.Count == 0 && mana.Activation.Count == 0 && mana.Costs is [TapCost] && Supports(definition, scry);
    }
}
