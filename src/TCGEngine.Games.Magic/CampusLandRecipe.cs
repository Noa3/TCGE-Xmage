// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The five Strixhaven Campuses: tapped entry, two-color mana, and an independent paid scry.</summary>
internal static class CampusLandRecipe
{
    internal const string ScrySuffix = ":campus_scry";
    private const string ScryText = "{4}, {T}: Scry 1.";
    private const string Reminder = " (Look at the top card of your library. You may put that card on the bottom.)";
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Colors =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Lorehold Campus"] = (MagicColors.Red, MagicColors.White),
            ["Prismari Campus"] = (MagicColors.Blue, MagicColors.Red),
            ["Quandrix Campus"] = (MagicColors.Green, MagicColors.Blue),
            ["Silverquill Campus"] = (MagicColors.White, MagicColors.Black),
            ["Witherbloom Campus"] = (MagicColors.Black, MagicColors.Green),
        };

    internal static bool Knows(string name) => Colors.ContainsKey(name);

    private static bool TryRead(string name, IReadOnlyList<string> types, string text,
        out (MagicColors First, MagicColors Second) colors, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        return Colors.TryGetValue(name, out colors) && types is [MagicCardTypes.Land] && fields.Length == 3
            && (fields[0] == "This land enters tapped." || fields[0] == name + " enters the battlefield tapped.")
            && fields[1] == $"{{T}}: Add {{{colors.First.Letter()}}} or {{{colors.Second.Letter()}}}."
            && IsScryText(fields[2]);
    }

    private static bool IsScryText(string text) => text == ScryText || text == ScryText + Reminder;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var colors, out var fields))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaOfEitherEffect(colors.First, colors.Second)], fields[1], isManaAbility: true),
            new ActivatedAbility(card.Id + ScrySuffix, "Scry 1", [new MagicManaCost(new(4, [])), new TapCost()], [],
                [new EntryScryEffect(1, forActivation: true)], fields[2])
        ], [], []);
    }

    private static bool Matches(CardDefinition definition, out (MagicColors First, MagicColors Second) colors, out string[] fields)
    {
        colors = default;
        fields = [];
        return definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
            && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && definition.RulesText == definition.OracleText
            && TryRead(definition.Name, definition.Types, definition.OracleText, out colors, out fields);
    }

    internal static bool IsScryActivation(ICardAbility ability) => ability is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0 }
        && ability.Id.EndsWith(ScrySuffix, StringComparison.Ordinal) && IsScryText(ability.Text)
        && ability.Costs is [MagicManaCost { Cost.Value: 4, Cost.Colors.Count: 0 }, TapCost]
        && ability.Effects is [EntryScryEffect { Count: 1, ForActivation: true }];

    internal static bool Supports(CardDefinition definition, ICardAbility ability) =>
        Matches(definition, out _, out var fields) && IsScryActivation(ability)
        && ability.Id == definition.Id + ScrySuffix && ability.Text == fields[2];

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition, out var colors, out var fields)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility mana, ActivatedAbility scry]
        && mana.Id == definition.Id + ":tap_mana" && mana.Text == fields[1] && mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Targets.Count == 0 && mana.Activation.Count == 0 && mana.Costs is [TapCost]
        && mana.Effects is [AddManaOfEitherEffect either] && either.First == colors.First && either.Second == colors.Second
        && Supports(definition, scry);
}
