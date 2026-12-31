// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The two check-land cycles: a controlled land of either listed type, then one of two mana colors.</summary>
internal static class CheckLandRecipe
{
    private readonly record struct Program(string First, string Second)
    {
        internal MagicColors FirstColor => MagicBasicLands.ColorOf(First);
        internal MagicColors SecondColor => MagicBasicLands.ColorOf(Second);
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Clifftop Retreat"] = new(MagicBasicLands.Mountain, MagicBasicLands.Plains),
        ["Dragonskull Summit"] = new(MagicBasicLands.Swamp, MagicBasicLands.Mountain),
        ["Drowned Catacomb"] = new(MagicBasicLands.Island, MagicBasicLands.Swamp),
        ["Glacial Fortress"] = new(MagicBasicLands.Plains, MagicBasicLands.Island),
        ["Hinterland Harbor"] = new(MagicBasicLands.Forest, MagicBasicLands.Island),
        ["Isolated Chapel"] = new(MagicBasicLands.Plains, MagicBasicLands.Swamp),
        ["Rootbound Crag"] = new(MagicBasicLands.Mountain, MagicBasicLands.Forest),
        ["Sulfur Falls"] = new(MagicBasicLands.Island, MagicBasicLands.Mountain),
        ["Sunpetal Grove"] = new(MagicBasicLands.Forest, MagicBasicLands.Plains),
        ["Woodland Cemetery"] = new(MagicBasicLands.Swamp, MagicBasicLands.Forest),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string WithArticle(string type) => (type == MagicBasicLands.Island ? "an " : "a ") + type;

    private static bool TryRead(string name, IReadOnlyList<string> types, string oracle, out Program program, out string manaText)
    {
        manaText = string.Empty;
        if (!Programs.TryGetValue(name, out program) || types is not [MagicCardTypes.Land]) return false;
        var fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2) return false;
        var suffix = $" tapped unless you control {WithArticle(program.First)} or {WithArticle(program.Second)}.";
        if (fields[0] != "This land enters" + suffix && fields[0] != name + " enters" + suffix
            && fields[0] != name + " enters the battlefield" + suffix) return false;
        var mana = $": Add {{{program.FirstColor.Letter()}}} or {{{program.SecondColor.Letter()}}}.";
        if (fields[1] != "{T}" + mana && fields[1] != "{tap}" + mana) return false;
        manaText = fields[1];
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, text, out var program, out var manaText))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaOfEitherEffect(program.FirstColor, program.SecondColor)], manaText, isManaAbility: true)
        ], [], []);
    }

    private static bool Matches(CardDefinition definition, out Program program, out string manaText)
    {
        program = default;
        manaText = string.Empty;
        return definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
            && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && definition.RulesText == definition.OracleText
            && TryRead(definition.Name, definition.Types, definition.OracleText, out program, out manaText);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition, out var program, out var manaText)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility mana]
        && mana.Id == definition.Id + ":tap_mana" && mana.Text == manaText && mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Costs is [TapCost] && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Effects is [AddManaOfEitherEffect either] && either.First == program.FirstColor && either.Second == program.SecondColor;

    internal static bool EntersTapped(MatchState state, CardInstance card) =>
        Matches(state.Cards.GetDefinition(card.Id), out var program, out _)
        // The move hook sees only the pre-entry battlefield, including already active type effects.
        && MagicRules.CountCurrentLands(state, card.Controller, program.First) == 0
        && MagicRules.CountCurrentLands(state, card.Controller, program.Second) == 0;
}
