// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Creatures target player controls get +2/+0 and gain haste until end of turn"
/// (Torrent of Souls' red branch): the chosen player's creatures receive the pump and the
/// keywords until end of turn.</summary>
internal sealed class TargetPlayerTeamPumpEffect(int power, int toughness, IReadOnlyList<string> keywords) : EffectComponent
{
    public override string Id => $"target-player-team:{power}:{toughness}:{string.Join("+", keywords)}";
    public override string Describe() => "creatures target player controls get "
        + $"{power:+#;-#;0}/{toughness:+#;-#;0}" + (keywords.Count == 0 ? "" : $" and gain {string.Join(" and ", keywords)}")
        + " until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.PlayerTargets is not [var player]) return;
        var recipients = context.State.Battlefields
            .Where(card => card.Controller == player && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .ToArray();
        var source = context.Resolution.Source.ToString();
        foreach (var creature in recipients)
        {
            if (power != 0)
                context.Runtime.AddCounterModifier(creature.Id, new StatModifier("power", power, source, context.State.TurnNumber));
            if (toughness != 0)
                context.Runtime.AddCounterModifier(creature.Id, new StatModifier("toughness", toughness, source, context.State.TurnNumber));
            foreach (var keyword in keywords)
                GrantKeywordUntilEndOfTurnEffect.TryGrant(creature, keyword, context.State.TurnNumber);
        }
        var caption = keywords.Count == 0 ? "" : $" and gain {string.Join(" and ", keywords)}";
        context.Log($"Creatures {player} controls get {power:+#;-#;0}/{toughness:+#;-#;0}{caption} until end of turn.");
    }
}
