// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete zero-cost artifact: one upkeep trigger and a separate immediate mana ability.</summary>
internal static class ManaCryptRecipe
{
    internal const string Name = "Mana Crypt";
    private const string TriggerSuffix = ":trigger0";
    private const string ManaSuffix = ":tap_mana";
    private const string UpkeepStart = "At the beginning of your upkeep, flip a coin. If you lose the flip, ";
    private const string Damage = " deals 3 damage to you.";

    private static string[]? ReadFields(string text) => text.Split('$') is
        [UpkeepStart + Name + Damage or UpkeepStart + "this artifact" + Damage, "{T}: Add {C}{C}." or "{tap}: Add {C}{C}."] and var fields
        ? fields : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not [MagicCardTypes.Artifact] || card.ManaCost != "{0}" || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || ReadFields(card.OracleText) is not { } fields)
            return new([], [card.OracleText], []);

        return new([
            new TriggeredAbility(card.Id + TriggerSuffix, "Triggered ability", TriggerType.OnTurnStart,
                [], [], [new CoinFlipEffect(null, new DamagePlayerEffect(3))], fields[0], step: nameof(MagicPhase.Upkeep)),
            new ActivatedAbility(card.Id + ManaSuffix, "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless, 2)], fields[1], isManaAbility: true),
        ], [], []);
    }

    internal static bool SupportsUpkeep(CardDefinition definition, TriggeredAbility ability) => definition.Name == Name
        && definition.Types is [MagicCardTypes.Artifact] && definition.PrintedManaCost == "{0}"
        && ReadFields(definition.OracleText) is { } fields && ability.Text == fields[0] && ability.Id == definition.Id + TriggerSuffix
        && ability is { Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep), NeedsOnBattlefield: true,
            Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
            Effects: [CoinFlipEffect { Then: null, Otherwise: DamagePlayerEffect { Amount: 3, Who: null } }] };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.Name == Name
        && card.RulesText == card.OracleText && ReadFields(card.OracleText) is { } fields
        && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && pool.GetManaCost(card).TotalRequired == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility upkeep, ActivatedAbility mana] && SupportsUpkeep(card, upkeep)
        && mana.Id == card.Id + ManaSuffix && mana.Text == fields[1]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [TapCost], Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 2 }] };
}
