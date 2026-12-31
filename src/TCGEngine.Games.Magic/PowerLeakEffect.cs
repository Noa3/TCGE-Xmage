// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "that player may pay any amount of mana. Power Leak deals 2 damage to that
/// player. Prevent X of that damage, where X is the amount of mana that player
/// paid this way." (Power Leak): the event player (the enchanted permanent's
/// controller) names an amount of mana to pay on resolution; the follow-up pays
/// it and deals the printed damage reduced by the amount paid.
/// </summary>
internal sealed class PowerLeakAmountEffect(int damage) : ResolutionChoiceEffect, IEventPlayerEffect
{
    internal int Damage { get; } = damage;

    public override string Id => $"power-leak-pay:{Damage}";
    public override string Describe() =>
        $"that player may pay any amount of mana; Power Leak deals {Damage} damage to that player, prevented equal to the mana paid";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Pay any amount of mana to prevent Power Leak's damage.";

    internal override DecisionKind Kind => DecisionKind.ChooseOne;

    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.EventController is { Player.IsValid: true } witness ? witness.Player : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var pool = state.Player(controller).Resources;
        var total = Enum.GetValues<MagicColors>().Sum(color => pool[color.ResourceKey()]);
        while (total > 0 && MagicMana.CanPay(state, controller, new MagicMana.ManaCost(total, Array.Empty<MagicColors>())) is not null)
            total--;
        return Enumerable.Range(0, total + 1)
            .Select(amount => new DecisionOption(amount.ToString(CultureInfo.InvariantCulture),
                amount == 0 ? "Pay no mana" : FormattableString.Invariant($"Pay {amount} mana")))
            .ToArray();
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected)
    {
        var paid = selected is [var id] && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            ? amount : 0;
        return [new PowerLeakPayAndPreventEffect(paid, Damage)];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

/// <summary>Pays the named amount and deals the reduced damage (Power Leak's follow-up).</summary>
internal sealed class PowerLeakPayAndPreventEffect(int paid, int damage) : EffectComponent
{
    internal int Paid { get; } = paid;
    internal int Damage { get; } = damage;

    public override string Id => $"power-leak-pay-and-prevent:{Paid}:{Damage}";
    public override string Describe() => $"pay {Paid} mana; prevent that much of the {Damage} damage";

    public override void Resolve(EffectContext context)
    {
        var payer = EventPlayer.Of(context) ?? context.Controller;
        var actuallyPaid = 0;
        if (Paid > 0)
        {
            var cost = new MagicMana.ManaCost(Paid, Array.Empty<MagicColors>());
            if (MagicMana.CanPay(context.State, payer, cost) is null)
            {
                MagicMana.Pay(context.State, payer, cost,
                    MagicMana.FirstPayment(context.State, payer, cost), context.Runtime);
                actuallyPaid = Paid;
            }
        }
        var dealt = Math.Max(0, Damage - actuallyPaid);
        if (dealt > 0)
            context.Runtime.DealDamageToPlayer(new PlayerDamage(
                context.Resolution.Source, context.Controller, payer, dealt));
        context.Log(actuallyPaid > 0
            ? FormattableString.Invariant($"{payer} pays {actuallyPaid} mana; {dealt} damage is dealt.")
            : "No mana is paid; the full damage is dealt.");
    }
}
