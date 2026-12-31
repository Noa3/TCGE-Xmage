// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole plain tapped dual lands with their one mandatory self-entry life trigger.</summary>
internal static class EntryGainDualLandRecipe
{
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Programs =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
    {
        ["A.I.M. Labs"] = (MagicColors.Blue, MagicColors.Black),
        ["Akoum Refuge"] = (MagicColors.Black, MagicColors.Red),
        ["Asgardian Citadel"] = (MagicColors.Red, MagicColors.White),
        ["Avengers Hangar"] = (MagicColors.White, MagicColors.Blue),
        ["Birnin Zana Plaza"] = (MagicColors.Green, MagicColors.White),
        ["Bloodfell Caves"] = (MagicColors.Black, MagicColors.Red),
        ["Blossoming Sands"] = (MagicColors.Green, MagicColors.White),
        ["Dimension X"] = (MagicColors.Red, MagicColors.White),
        ["Dismal Backwater"] = (MagicColors.Blue, MagicColors.Black),
        ["Fisk Tower"] = (MagicColors.White, MagicColors.Black),
        ["Foot Headquarters"] = (MagicColors.White, MagicColors.Black),
        ["Graypelt Refuge"] = (MagicColors.Green, MagicColors.White),
        ["Hell's Kitchen"] = (MagicColors.Black, MagicColors.Red),
        ["Illegitimate Business"] = (MagicColors.Black, MagicColors.Green),
        ["Jungle Hollow"] = (MagicColors.Black, MagicColors.Green),
        ["Jwar Isle Refuge"] = (MagicColors.Blue, MagicColors.Black),
        ["Kazandu Refuge"] = (MagicColors.Red, MagicColors.Green),
        ["Los Diablos Missile Base"] = (MagicColors.Red, MagicColors.Green),
        ["Mutant Town"] = (MagicColors.Green, MagicColors.Blue),
        ["Pym Technologies"] = (MagicColors.Green, MagicColors.Blue),
        ["Rugged Highlands"] = (MagicColors.Red, MagicColors.Green),
        ["Scoured Barrens"] = (MagicColors.White, MagicColors.Black),
        ["Sejiri Refuge"] = (MagicColors.White, MagicColors.Blue),
        ["Stark Industries"] = (MagicColors.Blue, MagicColors.Red),
        ["Subterranean Cavern"] = (MagicColors.Black, MagicColors.Green),
        ["Swiftwater Cliffs"] = (MagicColors.Blue, MagicColors.Red),
        ["TCRI Building"] = (MagicColors.Blue, MagicColors.Red),
        ["Thornwood Falls"] = (MagicColors.Green, MagicColors.Blue),
        ["Tranquil Cove"] = (MagicColors.White, MagicColors.Blue),
        ["Wind-Scarred Crag"] = (MagicColors.Red, MagicColors.White),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool MatchesText(string name, string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (!Programs.TryGetValue(name, out var colors) || fields.Length != 3) return false;
        // The punctuation-free self-entry field is an observed complete Thornwood Falls variant;
        // its runtime entry metadata must support the same literal instruction, not rewrite source data.
        var tapped = LandEntryRules.IsTappedClause(name, [MagicCardTypes.Land], fields[0]);
        var gain = fields[1] == "When " + name + " enters the battlefield, you gain 1 life."
            || fields[1] == "When " + name + " enters, you gain 1 life."
            || fields[1] == "When this land enters, you gain 1 life.";
        var mana = $": Add {{{colors.First.Letter()}}} or {{{colors.Second.Letter()}}}.";
        return tapped && gain && (fields[2] == "{T}" + mana || fields[2] == "{tap}" + mana);
    }
    private static bool Matches(CardDefinition definition, out string[] fields)
    {
        fields = [];
        return definition.PrintedManaCost == string.Empty && definition.Types.SequenceEqual(new[] { MagicCardTypes.Land })
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && definition.Keywords.Count == 0 && MatchesText(definition.Name, definition.OracleText, out fields);
    }
    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (card.ManaCost != string.Empty || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land })
            || card.Power != string.Empty || card.Toughness != string.Empty || !MatchesText(card.Name, text, out var fields))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        var colors = Programs[card.Name];
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaOfEitherEffect(colors.First, colors.Second)], fields[2], isManaAbility: true),
            new TriggeredAbility(card.Id + ":event0", fields[1][..fields[1].IndexOf(',')], TriggerType.OnEnterBattlefield,
                [], [], [new ChangeLifeEffect(1)], fields[1])
        ], [], []);
    }
    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (!Matches(definition, out var fields) || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0
            || pool.GetAbilities(definition) is not [ActivatedAbility mana, TriggeredAbility gain]) return false;
        var colors = Programs[definition.Name];
        return mana.Id == definition.Id + ":tap_mana" && mana.Text == fields[2] && mana.IsManaAbility
            && mana.Targets.Count == 0 && mana.Activation.Count == 0 && mana.Costs is [TapCost]
            && mana.Effects is [AddManaOfEitherEffect dual] && dual.First == colors.First && dual.Second == colors.Second
            && gain.Id == definition.Id + ":event0" && gain.Text == fields[1] && gain.Trigger == TriggerType.OnEnterBattlefield
            && gain.NeedsOnBattlefield && gain.Step.Length == 0 && gain.Conditions.Count == 0 && gain.Costs.Count == 0
            && gain.Targets.Count == 0 && gain.Effects is [ChangeLifeEffect { Value: StaticValue { Value: 1 }, Who: null }];
    }
}
