// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Duskmourn dual cycle: the living table's current life totals, then one of two printed mana colors.</summary>
internal static class DuskmournLifeLandRecipe
{
    private const int LifeThreshold = 13;
    private const string EntryText = "This land enters tapped unless a player has 13 or less life.";
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Colors =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Abandoned Campground"] = (MagicColors.White, MagicColors.Blue),
            ["Bleeding Woods"] = (MagicColors.Red, MagicColors.Green),
            ["Etched Cornfield"] = (MagicColors.Green, MagicColors.White),
            ["Lakeside Shack"] = (MagicColors.Green, MagicColors.Blue),
            ["Murky Sewer"] = (MagicColors.Blue, MagicColors.Black),
            ["Neglected Manor"] = (MagicColors.White, MagicColors.Black),
            ["Peculiar Lighthouse"] = (MagicColors.Blue, MagicColors.Red),
            ["Raucous Carnival"] = (MagicColors.Red, MagicColors.White),
            ["Razortrap Gorge"] = (MagicColors.Black, MagicColors.Red),
            ["Strangled Cemetery"] = (MagicColors.Black, MagicColors.Green),
        };

    internal static bool Knows(string name) => Colors.ContainsKey(name);

    private static bool TryRead(string name, IReadOnlyList<string> types, string text,
        out (MagicColors First, MagicColors Second) colors, out string manaText)
    {
        manaText = string.Empty;
        if (!Colors.TryGetValue(name, out colors) || types is not [MagicCardTypes.Land]) return false;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        manaText = $"{{T}}: Add {{{colors.First.Letter()}}} or {{{colors.Second.Letter()}}}.";
        return fields is [EntryText, var actualMana] && actualMana == manaText;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var colors, out var manaText))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaOfEitherEffect(colors.First, colors.Second)], manaText, isManaAbility: true)
        ], [], []);
    }

    private static bool Matches(CardDefinition definition, out (MagicColors First, MagicColors Second) colors, out string manaText)
    {
        colors = default;
        manaText = string.Empty;
        return definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
            && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && definition.RulesText == definition.OracleText
            && TryRead(definition.Name, definition.Types, definition.OracleText, out colors, out manaText);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition, out var colors, out var manaText)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility mana]
        && mana.Id == definition.Id + ":tap_mana" && mana.Text == manaText && mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Costs is [TapCost] && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Effects is [AddManaOfEitherEffect either] && either.First == colors.First && either.Second == colors.Second;

    internal static bool EntersTapped(MatchState state, CardInstance card) =>
        Matches(state.Cards.GetDefinition(card.Id), out _, out _)
        && !state.Players.Any(player => !player.HasLost && player.Life <= LifeThreshold);
}
