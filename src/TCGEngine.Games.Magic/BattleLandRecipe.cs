// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Typed nonbasic dual lands that enter tapped unless their controller already controls two basic lands.</summary>
internal static class BattleLandRecipe
{
    private static readonly IReadOnlyDictionary<string, (string First, string Second)> Types =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Canopy Vista"] = ("Forest", "Plains"),
            ["Cinder Glade"] = ("Mountain", "Forest"),
            ["Prairie Stream"] = ("Plains", "Island"),
            ["Smoldering Marsh"] = ("Swamp", "Mountain"),
            ["Sunken Hollow"] = ("Island", "Swamp"),
            ["Radiant Summit"] = ("Mountain", "Plains"),
            ["Vernal Fen"] = ("Swamp", "Forest"),
            ["Sodden Verdure"] = ("Forest", "Island"),
            ["Scorched Geyser"] = ("Island", "Mountain"),
            ["Eclipsed Steppe"] = ("Plains", "Swamp"),
        };

    internal static bool Knows(string name) => Types.ContainsKey(name);

    private static bool Matches(string name, IReadOnlyList<string> types, string text)
    {
        if (!Types.TryGetValue(name, out var pair) || types is not [MagicCardTypes.Land, var subtype]
            || subtype != pair.First + " " + pair.Second) return false;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2) return false;
        var first = MagicBasicLands.ColorOf(pair.First).Letter(); var second = MagicBasicLands.ColorOf(pair.Second).Letter();
        const string condition = " unless you control two or more basic lands.";
        return fields[0] == $"({{T}}: Add {{{first}}} or {{{second}}}.)"
            && (fields[1] == name + " enters the battlefield tapped" + condition
                || fields[1] == name + " enters tapped" + condition || fields[1] == "This land enters tapped" + condition);
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        // The mana sentence is reminder text. CR 305.6 supplies the abilities through the two types.
        var accepted = card.ManaCost.Length == 0 && card.Power.Length == 0 && card.Toughness.Length == 0
            && card.Loyalty is null && Matches(card.Name, card.Types, card.OracleText);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }

    internal static bool Matches(CardDefinition definition) => definition.PrintedManaCost == string.Empty
        && definition.ManaValue == 0 && definition.Costs.Count == 0 && definition.ManaColors.Count == 0
        && definition.Keywords.Count == 0 && definition.Stats.Power == 0 && definition.Stats.Toughness == 0
        && definition.Stats.Extra.Count == 0 && definition.RulesText == definition.OracleText
        && Matches(definition.Name, definition.Types, definition.OracleText);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null;

    internal static bool EntersTapped(MatchState state, CardInstance card) => Matches(state.Cards.GetDefinition(card.Id))
        && state.Battlefields.Count(other => other.Controller == card.Controller && MagicRules.IsCurrentLand(state, other)
            && MagicBasicLands.Is(state.Cards.GetDefinition(other.Id))) < 2;
}
