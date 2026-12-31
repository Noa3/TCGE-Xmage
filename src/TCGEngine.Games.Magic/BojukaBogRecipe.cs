// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BojukaBogRecipe
{
    internal const string Name = "Bojuka Bog";
    private const string TriggerSuffix = ":entry_exile_player_graveyard";

    private static bool MatchesText(string text, out string[] fields)
    {
        fields = text.Split('$', StringSplitOptions.TrimEntries);
        return fields.Length == 3 && LandEntryRules.IsTappedClause(Name, [MagicCardTypes.Land], fields[0])
            && fields[1] is "When Bojuka Bog enters the battlefield, exile all cards from target player's graveyard."
                or "When Bojuka Bog enters the battlefield, exile target player's graveyard."
                or "When this land enters, exile target player's graveyard."
            && fields[2] is "{T}: Add {B}." or "{tap}: Add {B}.";
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || card.Types is not [MagicCardTypes.Land] || card.ManaCost != string.Empty
            || card.Power != string.Empty || card.Toughness != string.Empty || card.Loyalty is not null
            || !MatchesText(card.OracleText, out var fields)) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Black)], fields[2], isManaAbility: true),
            new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnEnterBattlefield,
                [], [new PlayerTargetSpec()], [new ExileTargetPlayerGraveyardEffect()], fields[1])
        ], [], []);
    }

    internal static bool IsTrigger(TriggeredAbility ability) => ability.Id.EndsWith(TriggerSuffix, StringComparison.Ordinal)
        && ability.Trigger == TriggerType.OnEnterBattlefield && ability.NeedsOnBattlefield && ability.Step.Length == 0
        && ability.Conditions.Count == 0 && ability.Costs.Count == 0
        && ability.Targets is [PlayerTargetSpec { OpponentsOnly: false }] && ability.Effects is [ExileTargetPlayerGraveyardEffect];

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) =>
        card.Name == Name && card.Types is [MagicCardTypes.Land] && card.PrintedManaCost == string.Empty
        && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && card.OracleText == card.RulesText && MatchesText(card.OracleText, out var fields)
        && IsTrigger(ability) && ability.Id == card.Id + TriggerSuffix && ability.Text == fields[1] && ability.Name == Name;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility mana, TriggeredAbility ability] && Supports(card, ability)
        && MatchesText(card.OracleText, out var fields) && mana.Id == card.Id + ":tap_mana" && mana.Text == fields[2]
        && mana.IsManaAbility && mana.CanActivateOnSelf && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Costs is [TapCost] && mana.Effects is [AddManaEffect { Color: MagicColors.Black, Amount: 1 }];
}

internal sealed class ExileTargetPlayerGraveyardEffect : EffectComponent
{
    public override string Id => "exile-target-player-graveyard";
    public override string Describe() => "exile target player's graveyard";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is { } player)
            context.Runtime.ExileGraveyardTogether(player.Id);
    }
}
