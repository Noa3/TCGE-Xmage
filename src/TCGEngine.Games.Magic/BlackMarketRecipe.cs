// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The exact two-trigger Black Market program; no general counter-engine admission.</summary>
internal static class BlackMarketRecipe
{
    internal const string DeathText = "Whenever a creature dies, put a charge counter on Black Market.";
    internal const string MainText = "At the beginning of your precombat main phase, add {B} for each charge counter on Black Market.";
    internal static bool Matches(CardDefinition definition) => definition.Name == "Black Market"
        && definition.PrintedManaCost == "{3}{B}{B}" && definition.ManaValue == 3
        && definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment })
        && definition.OracleText == DeathText + "$" + MainText && definition.RulesText == definition.OracleText
        && definition.Keywords.Count == 0 && definition.Stats.Power == 0 && definition.Stats.Toughness == 0;
    internal static bool IsTrigger(CardDefinition definition, TriggeredAbility ability) => Matches(definition)
        && ability.Name == "Triggered ability" && ability.NeedsOnBattlefield
        && ability.Costs.Count == 0 && ability.Targets.Count == 0 && ability.Conditions.Count == 0
        && (IsDeath(definition, ability) || IsMana(definition, ability));
    internal static bool IsDeath(CardDefinition definition, TriggeredAbility ability) =>
        Matches(definition) && ability.Id == definition.Id + ":trigger0" && ability.Text == DeathText
        && ability.Trigger == TriggerType.OnDestroyed && ability.Step == string.Empty
        && ability.Effects is [AddCounterToSelfEffect { CounterType: "charge", Count: 1 }];
    internal static bool IsMana(CardDefinition definition, TriggeredAbility ability) =>
        Matches(definition) && ability.Id == definition.Id + ":trigger1" && ability.Text == MainText
        && ability.Trigger == TriggerType.OnTurnEnd && ability.Step == nameof(MagicPhase.PrecombatMain)
        && ability.Effects is [ScaledManaEffect { Color: MagicColors.Black, Amount: CountCountersOnSource { CounterType: "charge" } }];
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptBlackMarket(MagicCardPool pool, CardDefinition definition)
    {
        if (!BlackMarketRecipe.Matches(definition)) return false;
        var abilities = pool.GetAbilities(definition);
        var cost = pool.GetManaCost(definition);
        return cost.Value == 3 && cost.Colors.SequenceEqual(new[] { MagicColors.Black, MagicColors.Black })
            && abilities.Count == 2 && abilities.All(ability => ability is TriggeredAbility trigger && BlackMarketRecipe.IsTrigger(definition, trigger))
            && abilities.Select(ability => ability.Id).Distinct(StringComparer.Ordinal).Count() == 2
            && definition.Abilities.All(ability => ability is TriggeredAbility trigger && BlackMarketRecipe.IsTrigger(definition, trigger))
            && pool.GetActivatedAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
            && MagicCardPool.StaticEffectsOf(definition).Count == 0;
    }
}
