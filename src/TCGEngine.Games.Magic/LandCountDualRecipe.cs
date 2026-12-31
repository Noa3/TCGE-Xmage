// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The two printed land-count cycles, not a general conditional-entry parser.</summary>
internal static class LandCountDualRecipe
{
    private const int OtherLandThreshold = 2;
    private readonly record struct Program(bool AtLeast, MagicColors First, MagicColors Second);

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Blackcleave Cliffs"] = new(false, MagicColors.Black, MagicColors.Red),
        ["Blooming Marsh"] = new(false, MagicColors.Black, MagicColors.Green),
        ["Botanical Sanctum"] = new(false, MagicColors.Green, MagicColors.Blue),
        ["Concealed Courtyard"] = new(false, MagicColors.White, MagicColors.Black),
        ["Copperline Gorge"] = new(false, MagicColors.Red, MagicColors.Green),
        ["Darkslick Shores"] = new(false, MagicColors.Blue, MagicColors.Black),
        ["Inspiring Vantage"] = new(false, MagicColors.Red, MagicColors.White),
        ["Razorverge Thicket"] = new(false, MagicColors.Green, MagicColors.White),
        ["Seachrome Coast"] = new(false, MagicColors.White, MagicColors.Blue),
        ["Spirebluff Canal"] = new(false, MagicColors.Blue, MagicColors.Red),
        ["Deathcap Glade"] = new(true, MagicColors.Black, MagicColors.Green),
        ["Deserted Beach"] = new(true, MagicColors.White, MagicColors.Blue),
        ["Dreamroot Cascade"] = new(true, MagicColors.Green, MagicColors.Blue),
        ["Haunted Ridge"] = new(true, MagicColors.Black, MagicColors.Red),
        ["Overgrown Farmland"] = new(true, MagicColors.Green, MagicColors.White),
        ["Rockfall Vale"] = new(true, MagicColors.Red, MagicColors.Green),
        ["Shattered Sanctum"] = new(true, MagicColors.White, MagicColors.Black),
        ["Shipwreck Marsh"] = new(true, MagicColors.Blue, MagicColors.Black),
        ["Stormcarved Coast"] = new(true, MagicColors.Blue, MagicColors.Red),
        ["Sundown Pass"] = new(true, MagicColors.Red, MagicColors.White),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool TryRead(string name, string oracle, out Program program, out string manaText)
    {
        manaText = string.Empty;
        if (!Programs.TryGetValue(name, out program)) return false;
        var fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2) return false;
        var suffix = program.AtLeast ? " unless you control two or more other lands." : " unless you control two or fewer other lands.";
        if (fields[0] != name + " enters the battlefield tapped" + suffix && fields[0] != "This land enters tapped" + suffix)
            return false;
        var produced = $": Add {{{program.First.Letter()}}} or {{{program.Second.Letter()}}}.";
        if (fields[1] != "{T}" + produced && fields[1] != "{tap}" + produced) return false;
        manaText = fields[1];
        return true;
    }

    private static bool IsPlainLand(IReadOnlyList<string> types) => types is [MagicCardTypes.Land];

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!IsPlainLand(card.Types) || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0
            || !TryRead(card.Name, card.OracleText, out var program, out var manaText))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaOfEitherEffect(program.First, program.Second)], manaText, isManaAbility: true)
        ], [], []);
    }

    private static bool Matches(CardDefinition definition, out Program program, out string manaText)
    {
        program = default;
        manaText = string.Empty;
        return IsPlainLand(definition.Types) && definition.PrintedManaCost == string.Empty && definition.ManaValue == 0
            && definition.Costs.Count == 0 && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && definition.RulesText == definition.OracleText
            && TryRead(definition.Name, definition.OracleText, out program, out manaText);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition, out var program, out var manaText)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility mana]
        && mana.Id == definition.Id + ":tap_mana" && mana.Text == manaText && mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Costs is [TapCost] && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Effects is [AddManaOfEitherEffect either] && either.First == program.First && either.Second == program.Second;

    internal static bool EntersTapped(MatchState state, CardInstance card)
    {
        if (!Matches(state.Cards.GetDefinition(card.Id), out var program, out _)) return false;
        // The move hook runs before this card joins the battlefield, so the count is of other lands.
        var controlledLands = MagicRules.CountCurrentLands(state, card.Controller, basicLandType: null);
        return program.AtLeast ? controlledLands < OtherLandThreshold : controlledLands > OtherLandThreshold;
    }
}
