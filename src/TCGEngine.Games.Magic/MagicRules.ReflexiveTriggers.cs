// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // CR 603.12: the optional action of the completed resolution was performed ("When you do"): its reflexive trigger waits to
    // be put on the stack, controlled by the resolving ability's controller.
    private void CollectReflexiveTriggers(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(entry.SourceCard) is not { } source) return;
        var outer = entry.Resolution.Ability;
        var marks = source.TurnBound.Count(mark => mark.Kind == ReflexiveTriggerEffect.Tag && mark.Keyword == outer.Id);
        if (marks == 0) return;
        source.TurnBound.RemoveAll(mark => mark.Kind == ReflexiveTriggerEffect.Tag && mark.Keyword == outer.Id);
        if (ReflexiveTriggerEffect.In(outer.Effects).FirstOrDefault() is not { } reflexive) return;
        var inner = reflexive.For(outer);
        for (var index = 0; index < marks; index++)
        {
            _waitingTriggers.Add(new TriggerEngine.Pending
            {
                Id = string.Create(CultureInfo.InvariantCulture, $"{inner.Trigger}:{source.Id}:{_triggers.NextSequence++}"),
                Ability = inner, Source = source.Id, Controller = entry.Controller, Reason = "you did (reflexive trigger)",
                Targets = inner.Targets,
            });
            runtime.Log($"{entry.Controller} has a waiting reflexive trigger: {inner.Text}");
        }
    }
}
