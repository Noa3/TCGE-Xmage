// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The ten Murders at Karlov Manor tapped, typed duals with a self-entry Surveil 1 trigger.</summary>
internal static class SurveilLandRecipe
{
    internal const string TriggerSuffix = ":event0";
    private const string Reminder = " (Look at the top card of your library. You may put it into your graveyard.)";
    private static readonly IReadOnlyDictionary<string, (string First, string Second)> Types =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Commercial District"] = ("Mountain", "Forest"), ["Elegant Parlor"] = ("Mountain", "Plains"),
            ["Hedge Maze"] = ("Forest", "Island"), ["Lush Portico"] = ("Forest", "Plains"),
            ["Meticulous Archive"] = ("Plains", "Island"), ["Raucous Theater"] = ("Swamp", "Mountain"),
            ["Shadowy Backstreet"] = ("Plains", "Swamp"), ["Thundering Falls"] = ("Island", "Mountain"),
            ["Undercity Sewers"] = ("Island", "Swamp"), ["Underground Mortuary"] = ("Swamp", "Forest"),
        };

    internal static bool Knows(string name) => Types.ContainsKey(name);

    private static bool TryRead(string name, IReadOnlyList<string> types, string text, out string trigger)
    {
        trigger = string.Empty;
        if (!Types.TryGetValue(name, out var pair) || types is not [MagicCardTypes.Land, var subtype]
            || subtype != pair.First + " " + pair.Second) return false;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields is not [var mana, var entry, var clause] || !LandEntryRules.IsTappedClause(name, types, entry)) return false;
        var first = MagicBasicLands.ColorOf(pair.First).Letter(); var second = MagicBasicLands.ColorOf(pair.Second).Letter();
        if (mana != $"({{T}}: Add {{{first}}} or {{{second}}}.)") return false;
        const string modern = "When this land enters, surveil 1.";
        if (clause != $"When {name} enters the battlefield, surveil 1." && clause != modern && clause != modern + Reminder) return false;
        trigger = clause;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var clause)) return new([], [card.OracleText], []);
        // The parenthesized text is reminder text; the two basic land subtypes supply mana (CR 305.6).
        return new([new TriggeredAbility(card.Id + TriggerSuffix, "Surveil 1", TriggerType.OnEnterBattlefield,
            [], [], [new SurveilOneEffect(SurveilOneOrigin.EntryTrigger)], clause)], [], []);
    }

    internal static bool IsEntryProgram(ICardAbility ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step.Length: 0, Conditions.Count: 0,
            Costs.Count: 0, Targets.Count: 0, Effects: [SurveilOneEffect { Origin: SurveilOneOrigin.EntryTrigger }] }
        && ability.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal);

    internal static bool Supports(CardDefinition definition, ICardAbility trigger) => IsEntryProgram(trigger)
        && trigger.Id == definition.Id + TriggerSuffix && trigger.Name == "Surveil 1"
        && definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
        && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText
        && TryRead(definition.Name, definition.Types, definition.OracleText, out var clause) && trigger.Text == clause;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && Supports(definition, trigger)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.SpellEntryOf(definition.Id) is null;
}
