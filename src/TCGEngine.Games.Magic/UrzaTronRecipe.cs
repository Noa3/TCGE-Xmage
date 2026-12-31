// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The three complete Urza land programs, including the mandatory replacement amount.</summary>
internal static class UrzaTronRecipe
{
    private const string Suffix = ":tap_urza_tron_mana";
    private const string Mine = "Mine", Plant = "Power-Plant", Tower = "Tower";
    private sealed record Program(string OwnType, string First, string Second, int FullAmount);
    private static readonly Program MineProgram = new(Mine, Plant, Tower, 2);
    private static readonly Program PlantProgram = new(Plant, Mine, Tower, 2);
    private static readonly Program TowerProgram = new(Tower, Mine, Plant, 3);

    private static Program? ForName(string name) => name switch
    {
        "Urza's Mine" => MineProgram, "Urza's Power Plant" => PlantProgram, "Urza's Tower" => TowerProgram, _ => null,
    };

    internal static bool Knows(string name) => ForName(name) is not null;

    private static bool TryRead(string name, IReadOnlyList<string> types, string oracle, out Program program)
    {
        program = ForName(name)!;
        if (program is null || types is not [MagicCardTypes.Land, var subtype]
            || (subtype != "Urza's " + program.OwnType && subtype != "Urza’s " + program.OwnType
                && subtype != "Urza s " + program.OwnType)) return false;
        var amount = program.FullAmount == 3 ? "{C}{C}{C}" : "{C}{C}";
        var body = $": Add {{C}}. If you control an Urza's {program.First} and an Urza's {program.Second}, add {amount} instead.";
        return oracle == "{T}" + body || oracle == "{tap}" + body;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var program)) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + Suffix, "Add colorless mana", [new TapCost()], [],
                [new AddUrzaTronManaEffect(program.First, program.Second, program.FullAmount)], card.OracleText, isManaAbility: true)
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && card.RulesText == card.OracleText && TryRead(card.Name, card.Types, card.OracleText, out var program)
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility mana] && mana.Id == card.Id + Suffix && mana.Text == card.OracleText
        && mana.IsManaAbility && mana.CanActivateOnSelf && mana.Costs is [TapCost] && mana.Targets.Count == 0
        && mana.Activation.Count == 0 && mana.Effects is [AddUrzaTronManaEffect effect]
        && effect.First == program.First && effect.Second == program.Second && effect.FullAmount == program.FullAmount;
}

internal sealed class AddUrzaTronManaEffect(string first, string second, int fullAmount) : EffectComponent
{
    internal string First => first;
    internal string Second => second;
    internal int FullAmount => fullAmount;
    public override string Id => "mana-urza-tron";
    public override string Describe() => $"add one colorless mana, or {fullAmount} with Urza's {first} and Urza's {second}";

    internal int Amount(MatchState state, PlayerId controller)
    {
        var hasFirst = false;
        var hasSecond = false;
        foreach (var land in state.Battlefields)
        {
            if (land.Controller != controller || !MagicRules.IsCurrentLand(state, land)) continue;
            if (!MagicRules.HasCurrentLandSubtype(state, land, "Urza’s")) continue;
            hasFirst |= MagicRules.HasCurrentLandSubtype(state, land, first);
            hasSecond |= MagicRules.HasCurrentLandSubtype(state, land, second);
            if (hasFirst && hasSecond) return fullAmount;
        }
        return 1;
    }

    public override void Resolve(EffectContext context) =>
        new AddManaEffect(MagicColors.Colorless, Amount(context.State, context.Controller)).Resolve(context);
}
