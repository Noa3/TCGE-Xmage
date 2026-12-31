// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Typed nonbasic lands with a collective opponent-land entry threshold.</summary>
internal static class TurbulentLandRecipe
{
    private const int OpponentLandThreshold = 8;
    private const string EntryText = "This land enters tapped unless your opponents control eight or more lands.";
    private static readonly IReadOnlyDictionary<string, (string First, string Second)> Types =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Turbulent Crater"] = ("Swamp", "Mountain"),
            ["Turbulent Fen"] = ("Swamp", "Forest"),
            ["Turbulent Moor"] = ("Plains", "Swamp"),
            ["Turbulent Shore"] = ("Plains", "Island"),
            ["Turbulent Springs"] = ("Island", "Mountain"),
            ["Turbulent Steppe"] = ("Mountain", "Plains"),
            ["Turbulent Wetlands"] = ("Island", "Swamp"),
            ["Turbulent Wilderness"] = ("Forest", "Island"),
        };

    internal static bool Knows(string name) => Types.ContainsKey(name);

    private static bool Matches(string name, IReadOnlyList<string> types, string text)
    {
        if (!Types.TryGetValue(name, out var pair) || types is not [MagicCardTypes.Land, var subtypes]
            || subtypes != pair.First + " " + pair.Second) return false;
        var first = MagicBasicLands.ColorOf(pair.First).Letter();
        var second = MagicBasicLands.ColorOf(pair.Second).Letter();
        var reminder = $"({{T}}: Add {{{first}}} or {{{second}}}.)";
        return text.Split('$', StringSplitOptions.TrimEntries) is [var mana, EntryText] && mana == reminder;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        // The printed mana sentence is reminder text; the basic land types supply both abilities.
        var accepted = card.ManaCost.Length == 0 && card.Power.Length == 0 && card.Toughness.Length == 0
            && card.Loyalty is null && Matches(card.Name, card.Types, card.OracleText);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }

    private static bool Matches(CardDefinition definition) => definition.PrintedManaCost == string.Empty
        && definition.ManaValue == 0 && definition.Costs.Count == 0 && definition.ManaColors.Count == 0
        && definition.Keywords.Count == 0 && definition.Stats.Power == 0 && definition.Stats.Toughness == 0
        && definition.Stats.Extra.Count == 0 && definition.RulesText == definition.OracleText
        && Matches(definition.Name, definition.Types, definition.OracleText);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null;

    internal static bool EntersTapped(MagicRules rules, MatchState state, CardInstance entering)
    {
        if (!Matches(state.Cards.GetDefinition(entering.Id))) return false;
        // Use the same living opponent domain as the rest of the game. All members of an entry
        // batch are checked before any are placed, so an incoming opposing land cannot qualify.
        var opponents = rules.OpponentsOf(state, entering.Controller);
        var total = 0;
        foreach (var card in state.Battlefields)
            if (opponents.Contains(card.Controller) && MagicRules.IsCurrentLand(state, card)
                && ++total == OpponentLandThreshold)
                return false;
        return true;
    }
}
