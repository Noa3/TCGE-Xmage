// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private DecisionValidation ApplyProliferate(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ProliferateChoice.Validate(state, request, answer);
        if (!validation.Success) return validation;
        var entry = ProliferateChoice.EntryFor(state, request)!;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        foreach (var chosen in answer.SelectedOptionIds)
        {
            var value = long.Parse(chosen[(chosen.IndexOf(':') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture);
            if (chosen.StartsWith("card:", StringComparison.Ordinal))
            {
                var card = state.Cards.Get(new CardInstanceId(value));
                foreach (var kind in card.Counters.Where(counter => counter.Amount > 0).Select(counter => counter.Type).Distinct(StringComparer.Ordinal).ToArray())
                    runtime.AddCounter(card.Id, kind, 1);
            }
            else
            {
                if (CounterReplacementStatics.PlayersCantGetCounters(state)) continue;
                var player = state.Player(new PlayerId((int)value));
                player.Resources.Add(MagicCounters.Poison, 1);
                runtime.Log($"{player.Id} gets a poison counter ({player.Resources[MagicCounters.Poison]} total).");
            }
        }
        ContinueAfter<ProliferateEffect>(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
