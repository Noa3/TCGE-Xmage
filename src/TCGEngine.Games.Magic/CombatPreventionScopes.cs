// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Prevent all combat damage that would be dealt to players this turn."</summary>
internal sealed class PreventAllCombatDamageToPlayersThisTurnEffect : EffectComponent
{
    internal const string Key = "magic.prevent-combat-damage-to-players.turn";
    public override string Id => "prevent-combat-damage-to-players-until-eot";
    public override string Describe() => "prevent all combat damage that would be dealt to players this turn";

    public override void Resolve(EffectContext context)
    {
        var player = context.State.Player(context.Controller);
        var before = player.Resources[Key];
        var turn = context.State.TurnNumber;
        if (before != turn)
        {
            player.Resources.Set(Key, turn);
            context.Runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, turn));
        }
        context.Log("Combat damage to players is prevented this turn.");
    }

    internal static bool Applies(MatchState state) => state.TurnNumber > 0
        && state.Players.Any(player => player.Resources[Key] == state.TurnNumber);

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            var before = player.Resources[Key];
            if (before <= 0 || before > state.TurnNumber) continue;
            player.Resources.Set(Key, 0);
            runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, 0));
        }
    }
}

/// <summary>"Prevent all combat damage that would be dealt this turn by creatures with no +1/+1 counters on them."</summary>
internal sealed class PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect : EffectComponent
{
    internal const string Key = "magic.prevent-combat-damage-no-plus-counter.turn";
    public override string Id => "prevent-combat-damage-no-plus-one-counter-until-eot";
    public override string Describe() => "prevent all combat damage by creatures with no +1/+1 counters on them this turn";

    public override void Resolve(EffectContext context)
    {
        var player = context.State.Player(context.Controller);
        var before = player.Resources[Key];
        var turn = context.State.TurnNumber;
        if (before != turn)
        {
            player.Resources.Set(Key, turn);
            context.Runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, turn));
        }
        context.Log("Combat damage by creatures with no +1/+1 counters is prevented this turn.");
    }

    internal static bool Prevents(MatchState state, CardInstanceId source) =>
        state.TurnNumber > 0 && state.Players.Any(player => player.Resources[Key] == state.TurnNumber)
        && state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield } card
        && MagicRules.HasCurrentType(state, source, MagicCardTypes.Creature)
        && card.CounterTotal(MagicCounters.PlusOnePlusOne) == 0;

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            var before = player.Resources[Key];
            if (before <= 0 || before > state.TurnNumber) continue;
            player.Resources.Set(Key, 0);
            runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, 0));
        }
    }
}

/// <summary>"Prevent all combat damage that would be dealt by creatures other than target creature this turn."</summary>
internal sealed class PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect : EffectComponent
{
    internal const string KeyPrefix = "magic.prevent-combat-damage-other-than.turn:";
    public override string Id => "prevent-combat-damage-by-creatures-other-than-target-until-eot";
    public override string Describe() => "prevent all combat damage by creatures other than target creature this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { } target) return;
        var key = KeyPrefix + target.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var player = context.State.Player(context.Controller);
        var before = player.Resources[key];
        var turn = context.State.TurnNumber;
        if (before != turn)
        {
            player.Resources.Set(key, turn);
            context.Runtime.Emit(new ResourceChangedEvent(player.Id, key, before, turn));
        }
        context.Log($"Combat damage by creatures other than {MagicCardNames.Name(context, target)} is prevented this turn.");
    }

    internal static bool Prevents(MatchState state, CardInstanceId source)
    {
        if (state.TurnNumber <= 0) return false;
        foreach (var player in state.Players)
            foreach (var resource in player.Resources.Amounts)
            {
                if (!resource.Key.StartsWith(KeyPrefix, StringComparison.Ordinal)
                    || resource.Value != state.TurnNumber
                    || !long.TryParse(resource.Key[KeyPrefix.Length..], System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out var target))
                    continue;
                if (source.Value != target) return true;
            }
        return false;
    }

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
            foreach (var key in player.Resources.Amounts.Keys.Where(key => key.StartsWith(KeyPrefix, StringComparison.Ordinal)).ToArray())
            {
                var before = player.Resources[key];
                if (before <= 0 || before > state.TurnNumber) continue;
                player.Resources.Set(key, 0);
                runtime.Emit(new ResourceChangedEvent(player.Id, key, before, 0));
            }
    }
}

/// <summary>
/// "Prevent all combat damage that would be dealt this turn by attacking creatures / creatures without trample / creatures with
/// power N or less." (Harmless Assault, Tanglesap, Vine Snare): the group is decided as the damage is dealt, so a creature that
/// gains trample or shrinks after the spell resolved is judged as it is then.
/// </summary>
internal sealed class PreventCombatDamageByGroupThisTurnEffect : EffectComponent
{
    internal enum Group { Attacking, WithoutTrample, PowerOrLess }

    private const string Prefix = "magic.prevent-combat-damage-by-group.";
    private const int HighestPower = 20;

    internal PreventCombatDamageByGroupThisTurnEffect(Group group, int power = 0)
    {
        if (group is Group.PowerOrLess && power is < 0 or > HighestPower) throw new ArgumentOutOfRangeException(nameof(power));
        Kind = group;
        Power = power;
    }

    internal Group Kind { get; }
    internal int Power { get; }

    private string Key => KeyOf(Kind, Power);

    private static string KeyOf(Group group, int power) => group is Group.PowerOrLess ? $"{Prefix}power-{power}.turn" : $"{Prefix}{group}.turn";

    private static IEnumerable<(Group Group, int Power)> AllKeys() =>
        new[] { (Group.Attacking, 0), (Group.WithoutTrample, 0) }.Concat(Enumerable.Range(0, HighestPower + 1).Select(power => (Group.PowerOrLess, power)));

    public override string Id => $"prevent-combat-damage-by-group:{Kind}:{Power}";

    public override string Describe() => Kind switch
    {
        Group.Attacking => "prevent all combat damage by attacking creatures this turn",
        Group.WithoutTrample => "prevent all combat damage by creatures without trample this turn",
        _ => $"prevent all combat damage by creatures with power {Power} or less this turn",
    };

    public override void Resolve(EffectContext context)
    {
        var player = context.State.Player(context.Controller);
        var before = player.Resources[Key];
        var turn = context.State.TurnNumber;
        if (before != turn)
        {
            player.Resources.Set(Key, turn);
            context.Runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, turn));
        }
        context.Log($"Combat damage is prevented this turn: {Describe()}.");
    }

    internal static bool Prevents(MatchState state, CardInstanceId source)
    {
        if (state.TurnNumber <= 0 || state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } card
            || !MagicRules.HasCurrentType(state, source, MagicCardTypes.Creature)) return false;
        foreach (var (group, power) in AllKeys())
        {
            if (!state.Players.Any(player => player.Resources[KeyOf(group, power)] == state.TurnNumber)) continue;
            var inGroup = group switch
            {
                Group.Attacking => card.IsAttacking,
                Group.WithoutTrample => !MagicRules.SourceHasDamageKeyword(state, source, MagicKeywords.Trample),
                _ => MagicRules.PowerOf(state, card) <= power,
            };
            if (inGroup) return true;
        }
        return false;
    }

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
            foreach (var (group, power) in AllKeys())
            {
                var key = KeyOf(group, power);
                var before = player.Resources[key];
                if (before <= 0 || before > state.TurnNumber) continue;
                player.Resources.Set(key, 0);
                runtime.Emit(new ResourceChangedEvent(player.Id, key, before, 0));
            }
    }
}
