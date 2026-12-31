// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PiranhaMarshRecipe
{
    internal const string Name = "Piranha Marsh";
    private const string TriggerSuffix = ":entry_player_life_loss";

    private static bool MatchesText(string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        return fields.Length == 3 && LandEntryRules.IsTappedClause(Name, [MagicCardTypes.Land], fields[0])
            && fields[1] is "When Piranha Marsh enters the battlefield, target player loses 1 life."
                or "When Piranha Marsh enters, target player loses 1 life."
                or "When this land enters, target player loses 1 life."
            && fields[2] is "{T}: Add {B}." or "{tap}: Add {B}.";
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost != string.Empty || card.Types is not [MagicCardTypes.Land] || card.Power != string.Empty
            || card.Toughness != string.Empty || card.Loyalty is not null || !MatchesText(card.OracleText, out var fields))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Black)], fields[2], isManaAbility: true),
            new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnEnterBattlefield,
                [], [new PlayerTargetSpec()], [new LoseLifeTargetPlayerEffect(1)], fields[1])
        ], [], []);
    }

    internal static bool IsTrigger(TriggeredAbility trigger) => trigger.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        && trigger.Trigger == TriggerType.OnEnterBattlefield && trigger.NeedsOnBattlefield && trigger.Step.Length == 0
        && trigger.Conditions.Count == 0 && trigger.Costs.Count == 0
        && trigger.Targets is [PlayerTargetSpec { OpponentsOnly: false }]
        && trigger.Effects is [LoseLifeTargetPlayerEffect { Amount: 1 }];

    internal static bool Supports(CardDefinition definition, TriggeredAbility trigger) =>
        definition.Name == Name && definition.PrintedManaCost == string.Empty && definition.Types is [MagicCardTypes.Land]
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.OracleText, out var fields)
        && IsTrigger(trigger) && trigger.Id == definition.Id + TriggerSuffix && trigger.Text == fields[1];

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.GetAbilities(definition) is [ActivatedAbility mana, TriggeredAbility trigger] && Supports(definition, trigger)
        && MatchesText(definition.OracleText, out var fields) && mana.Id == definition.Id + ":tap_mana"
        && mana.Text == fields[2] && mana.IsManaAbility && mana.Activation.Count == 0 && mana.Targets.Count == 0
        && mana.Costs is [TapCost] && mana.Effects is [AddManaEffect { Color: MagicColors.Black, Amount: 1 }];
}
