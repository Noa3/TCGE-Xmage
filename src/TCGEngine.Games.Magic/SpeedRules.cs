// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Speed (CR 702.178): a player's speed counter count, kept in their resources. A permanent with
/// "Start your engines!" gives its controller 1 speed on entry (if below 1) and the chance to add a
/// speed counter at the beginning of each precombat main phase (up to 4); "Max speed" abilities only
/// function at 4 speed.
/// </summary>
public static class SpeedRules
{
    public const string Key = "magic.speed";

    internal static readonly TriggeredAbility PrecombatRule = new("magic.rule.speed.precombat",
        "Start your engines! — you may put a speed counter on yourself", TriggerType.OnTurnStart, [], [],
        [new OptionalTriggerEffect([new GainSpeedEffect(toOne: false)])], "Start your engines!",
        needsOnBattlefield: false);

    internal static int Of(MatchState state, PlayerId player) =>
        state.TryGetPlayer(player, out var target) ? Math.Clamp(target.Resources[Key], 0, 4) : 0;

    internal static bool HasMaxSpeed(MatchState state, PlayerId player) => Of(state, player) >= 4;

    internal static bool HasStartYourEngines(MatchState state, CardInstance card) =>
        state.Cards.GetDefinition(card.Id).Keywords.Contains(MagicKeywords.StartYourEngines);

    internal static void SetSpeed(MatchState state, IEffectRuntime runtime, PlayerId player, int value)
    {
        var target = state.Player(player);
        var clamped = Math.Clamp(value, 0, 4);
        var old = target.Resources[Key];
        if (old == clamped) return;
        target.Resources.Set(Key, clamped);
        runtime.Emit(new ResourceChangedEvent(player, Key, old, clamped));
        runtime.Log($"{player} has {clamped} speed.");
    }

    internal static string? EntrySource(ICardAbility? ability) =>
        ability is TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "",
            Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, Effects: [GainSpeedEffect { ToOne: true }] }
        && ability.Id.EndsWith(":start-your-engines", StringComparison.Ordinal)
            ? ability.Id[..^":start-your-engines".Length] : null;

    internal static bool SupportsEntry(CardDefinition definition, TriggeredAbility ability) =>
        EntrySource(ability) == definition.Id
        && definition.Keywords.Contains(MagicKeywords.StartYourEngines)
        && ability.Text == "Start your engines!";
}

/// <summary>Gain speed: to at least 1 on entry, or by one in the precombat main phase.</summary>
internal sealed class GainSpeedEffect(bool toOne) : EffectComponent
{
    internal bool ToOne { get; } = toOne;
    public override string Id => ToOne ? "speed-to-one" : "speed-plus-one";
    public override string Describe() => ToOne ? "get 1 speed if you have less than 1 speed" : "put a speed counter on yourself";

    public override void Resolve(EffectContext ctx)
    {
        var speed = SpeedRules.Of(ctx.State, ctx.Controller);
        SpeedRules.SetSpeed(ctx.State, ctx.Runtime, ctx.Controller, ToOne ? Math.Max(speed, 1) : speed + 1);
    }
}

/// <summary>"Max speed" (4 speed): gates activations and triggers.</summary>
internal sealed class MaxSpeedCondition : ICondition
{
    internal static readonly MaxSpeedCondition Instance = new();
    public bool IsMet(EffectContext context) => SpeedRules.HasMaxSpeed(context.State, context.Controller);
    public string Describe() => "you have max speed";
}

public sealed partial class MagicRules
{
    private void CollectSpeedStep(MatchState state, string phase)
    {
        if (phase != nameof(MagicPhase.PrecombatMain)) return;
        foreach (var activeId in state.ActivePlayers)
        {
            var active = state.Player(activeId);
            if (active.HasLost || SpeedRules.Of(state, activeId) >= 4) continue;
            if (!state.Battlefields.Any(card => card.Controller == activeId && SpeedRules.HasStartYourEngines(state, card))) continue;
            QueueRoyal(SpeedRules.PrecombatRule, activeId);
        }
    }
}
