// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Take an extra turn after this one. At the beginning of that turn's end step, you lose the
/// game." (Final Fortune, Last Chance): resolution schedules the extra turn
/// (SelfExtraTurnRecipe.ExtraTurnInstruction, dispatched by the turn sequence) and a delayed
/// record on the caster due at that extra turn's end step, where it becomes a delayed trigger
/// whose LoseGameEffect ends the caster (MagicRules.CollectFinalFortuneTriggers) - the Pact
/// pattern with the end step in place of the upkeep.
/// </summary>
internal sealed class FinalFortuneDelayedEffect : EffectComponent
{
    internal const string Kind = "magic.final-fortune-end-step";

    /// <summary>Whether this is a collected final-fortune lose trigger (the automatic placement path).</summary>
    internal static bool IsTrigger(ICardAbility? ability) => ability is TriggeredAbility { Id: var id }
        && id.StartsWith("magic.final-fortune-lose:", StringComparison.Ordinal)
        && ability.Effects is [LoseGameEffect];

    public override string Id => "final-fortune-next-end-step";
    public override string Describe() => "at the beginning of that turn's end step, you lose the game";

    public override void Resolve(EffectContext ctx)
    {
        var state = ctx.State;
        if (!state.TryGetPlayer(ctx.Controller, out var player) || player.HasLost) return;
        // The extra turn is inserted immediately after the current turn (CR 500.7), so it is
        // simply the next turn number, whoever is active when this resolves.
        var due = checked(state.TurnNumber + 1);
        var detail = FormattableString.Invariant($"{ctx.Resolution.Source.Value}");
        player.Delayed.Add(new DelayedEffect(nameof(MagicPhase.End), due, Kind, 0, detail));
        ctx.Log($"{ctx.Controller} loses the game at the beginning of that turn's end step.");
    }
}

public sealed partial class MagicRules
{
    private void CollectFinalFortuneTriggers(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.End)) return;
        foreach (var player in state.Players.ToList())
        {
            var due = player.Delayed.Where(effect =>
                effect.Kind == FinalFortuneDelayedEffect.Kind && effect.Step == nameof(MagicPhase.End)
                && effect.OnTurnNumber == state.TurnNumber).ToArray();
            foreach (var effect in due)
            {
                player.Delayed.Remove(effect);
                if (player.HasLost) continue;
                if (!long.TryParse(effect.Detail, NumberStyles.None, CultureInfo.InvariantCulture, out var sourceId)) continue;
                var source = new CardInstanceId(sourceId);
                var name = state.Cards.TryGet(source) is { } card ? state.Cards.GetDefinition(card.Id).Name : "Final Fortune";
                var text = "At the beginning of that turn's end step, you lose the game.";
                var ability = new TriggeredAbility($"magic.final-fortune-lose:{sourceId}:{state.TurnNumber}", name,
                    TriggerType.OnTurnEnd, [], [],
                    [new LoseGameEffect("the extra turn ended")],
                    text, step: nameof(MagicPhase.End));
                _waitingTriggers.Add(new TriggerEngine.Pending
                {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{source}:{_triggers.NextSequence++}"),
                    Ability = ability, Source = source, Controller = player.Id,
                    Reason = "the beginning of that turn's end step",
                });
                runtime.Log($"{player.Id} has a waiting final fortune trigger: {name}");
            }
        }
    }
}
