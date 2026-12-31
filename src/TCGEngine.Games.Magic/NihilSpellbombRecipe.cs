// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class NihilSpellbombRecipe
{
    internal const string Name = "Nihil Spellbomb";
    private const string SweepSuffix = ":sacrifice_exile_player_graveyard";
    private const string DrawSuffix = ":graveyard_pay_black_draw";
    private const string OldSweep = "Exile all cards from target player's graveyard.";
    private const string Sweep = "Exile target player's graveyard.";
    private const string Draw = "When Nihil Spellbomb is put into a graveyard from the battlefield, you may pay {B}. If you do, draw a card.";

    private static bool Printing(string id, string? set, string? number) => (id, set, number) is
        (("nihil-spellbomb|commander-2013", "Commander 2013", "249")
        or ("nihil-spellbomb|scars-of-mirrodin", "Scars of Mirrodin", "187")
        or ("nihil-spellbomb|commander-2017", "Commander 2017", "218")
        or ("nihil-spellbomb|the-brothers-war-commander", "The Brothers' War Commander", "152"));

    private static bool Text(string text, out string[] fields)
    {
        fields = text.Split('$');
        return fields is ["{T}, Sacrifice Nihil Spellbomb: " + OldSweep
            or "{tap}, Sacrifice Nihil Spellbomb: " + OldSweep
            or "{T}, Sacrifice Nihil Spellbomb: " + Sweep, Draw];
    }

    internal static OracleInterpreter.Result Read(XmageCard card) => card.Name == Name
        && Printing(card.Id, card.SetName, card.CollectorNumber) && card.Types is [MagicCardTypes.Artifact]
        && card.ManaCost == "{1}" && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Text(card.OracleText, out var fields)
        ? new([
            new ActivatedAbility(card.Id + SweepSuffix, "Exile target player's graveyard",
                [new TapCost(), new SacrificeCost(1)], [new PlayerTargetSpec()], [new ExileTargetPlayerGraveyardEffect()], fields[0]),
            new TriggeredAbility(card.Id + DrawSuffix, Name, TriggerType.OnLeavesBattlefield, [], [],
                [new SpellbombDrawPaymentEffect()], fields[1], needsOnBattlefield: false),
        ], [], [])
        : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card, out string[] fields) => Text(card.OracleText, out fields)
        && card.Name == Name && Printing(card.Id, card.SetCode, card.CollectorNumber)
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == "{1}" && card.ManaValue == 1
        && card.ManaColors.Count == 0 && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static bool SupportsSweep(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability.Id == card.Id + SweepSuffix && ability.Text == fields[0]
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
            Costs: [TapCost, SacrificeCost { Count: 1 }], Targets: [PlayerTargetSpec { OpponentsOnly: false }],
            Effects: [ExileTargetPlayerGraveyardEffect] };

    internal static bool SupportsDraw(CardDefinition card, TriggeredAbility ability) => Matches(card, out var fields)
        && ability.Id == card.Id + DrawSuffix && ability.Text == fields[1] && ability.Name == Name
        && ability.Trigger == TriggerType.OnLeavesBattlefield && !ability.NeedsOnBattlefield && ability.Step.Length == 0
        && ability.Costs.Count == 0 && ability.Conditions.Count == 0 && ability.Targets.Count == 0
        && ability.Effects is [SpellbombDrawPaymentEffect];

    internal static string? DrawDefinitionId(TriggeredAbility ability) => ability.Id.EndsWith(DrawSuffix, StringComparison.Ordinal)
        ? ability.Id[..^DrawSuffix.Length] : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out _)
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility sweep, TriggeredAbility draw]
        && SupportsSweep(card, sweep) && SupportsDraw(card, draw);
}

internal sealed class SpellbombDrawPaymentEffect : EffectComponent
{
    internal const string Prefix = "magic.spellbomb-draw-payment:";
    internal const string Prompt = "You may pay {B} to draw a card.";
    internal static MagicMana.ManaCost Cost { get; } = new(0, [MagicColors.Black]);
    internal static string Key(long id) => FormattableString.Invariant($"{Prefix}{id}");
    internal static bool IsQuestion(string? key) => key?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static DecisionOption[] Options(MatchState state, PlayerId payer) =>
        MagicPayment.Options(MagicMana.PaymentOptions(state, payer, Cost))
            .Select(option => option.Id == DecisionOptions.Decline ? option with { Label = "Do not pay; do not draw" } : option).ToArray();

    public override string Id => "spellbomb-pay-black-to-draw";
    public override string Describe() => "you may pay {B}; if you do, draw a card";

    public override void Resolve(EffectContext context)
    {
        var resolution = context.Resolution;
        var id = context.Runtime.NewDecisionId();
        resolution.SuspendForDecision(id);
        context.State.OpenPayment(id, new PendingPayment(context.Controller, 1, Prompt, resolution.Id.Value));
        context.Runtime.CreateDecision(new DecisionRequest(id, context.Controller, DecisionKind.PayMana, Prompt,
            Options(context.State, context.Controller), 1, 1, Key(resolution.Id.Value)));
    }
}
