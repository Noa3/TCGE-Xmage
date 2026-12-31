// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the beginning of your next upkeep, pay {cost}. If you don't, you lose the game." (the Pact
/// cycle): resolution schedules a delayed record on the caster; at the caster's next upkeep
/// (MagicRules.CollectPactTriggers) it becomes a delayed trigger whose UnlessPaymentEffect asks
/// for the payment (fixed coloured cost) and loses the game for the caster on a decline.
/// </summary>
internal sealed class PactDelayedEffect(MagicMana.ManaCost cost) : EffectComponent
{
    internal MagicMana.ManaCost Cost { get; } = cost;
    internal const string Kind = "magic.pact-next-upkeep";

    /// <summary>Whether this is a collected pact payment trigger (the automatic placement path).</summary>
    internal static bool IsTrigger(ICardAbility? ability) => ability is TriggeredAbility { Id: var id }
        && id.StartsWith("magic.pact-pay:", StringComparison.Ordinal)
        && ability.Effects is [UnlessPaymentEffect];

    public override string Id => $"pact-pay:{Cost.Describe()}";
    public override string Describe() => $"at the beginning of your next upkeep, pay {Cost.Describe()} or lose the game";

    public override void Resolve(EffectContext ctx)
    {
        var state = ctx.State;
        if (!state.TryGetPlayer(ctx.Controller, out var player) || player.HasLost) return;
        var order = state.TurnOrder.ToList();
        var distance = order.Count;
        if (order.Count > 0 && order.IndexOf(ctx.Controller) >= 0 && order.IndexOf(state.ActivePlayer) >= 0)
        {
            distance = order.IndexOf(ctx.Controller) - order.IndexOf(state.ActivePlayer);
            if (distance <= 0) distance += order.Count;
        }
        var due = checked(state.TurnNumber + distance);
        var detail = FormattableString.Invariant($"{ctx.Resolution.Source.Value}:{Cost.Describe()}");
        player.Delayed.Add(new DelayedEffect(nameof(MagicPhase.Upkeep), due, Kind, Cost.TotalRequired, detail));
        ctx.Log($"{ctx.Controller} will pay {Cost.Describe()} at the beginning of their next upkeep or lose the game.");
    }
}

public sealed partial class MagicRules
{
    private void CollectPactTriggers(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.Upkeep)) return;
        foreach (var player in state.Players.ToList())
        {
            var due = player.Delayed.Where(effect =>
                effect.Kind == PactDelayedEffect.Kind && effect.Step == nameof(MagicPhase.Upkeep)
                && effect.OnTurnNumber == state.TurnNumber).ToArray();
            foreach (var effect in due)
            {
                player.Delayed.Remove(effect);
                if (player.HasLost) continue;
                if (effect.Detail?.Split(':', 2) is not [var sourceText, var costText]
                    || !long.TryParse(sourceText, NumberStyles.None, CultureInfo.InvariantCulture, out var sourceId)
                    || ParsePactCost(costText) is not { } cost) continue;
                var source = new CardInstanceId(sourceId);
                var name = state.Cards.TryGet(source) is { } card ? state.Cards.GetDefinition(card.Id).Name : "Pact";
                var text = $"At the beginning of your next upkeep, pay {cost.Describe()}. If you don't, you lose the game.";
                var ability = new TriggeredAbility($"magic.pact-pay:{sourceId}:{state.TurnNumber}", name,
                    TriggerType.OnTurnStart, [], [],
                    [new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.ThatPlayer, new StaticValue(0)),
                        new LoseGameEffect("didn't pay the pact"), null, cost)],
                    text, step: nameof(MagicPhase.Upkeep));
                _waitingTriggers.Add(new TriggerEngine.Pending
                {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{source}:{_triggers.NextSequence++}"),
                    Ability = ability, Source = source, Controller = player.Id,
                    Reason = "the beginning of your next upkeep",
                });
                runtime.Log($"{player.Id} has a waiting pact trigger: {name}");
            }
        }
    }

    private static MagicMana.ManaCost? ParsePactCost(string text)
    {
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (Match symbol in Regex.Matches(text, @"\{(\d{1,2}|[WUBRG])\}"))
        {
            var part = symbol.Groups[1].Value;
            if (char.IsDigit(part[0])) generic += int.Parse(part, CultureInfo.InvariantCulture);
            else colors.Add(part[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
            });
        }
        return generic + colors.Count > 0 ? new MagicMana.ManaCost(generic, colors) : null;
    }
}
