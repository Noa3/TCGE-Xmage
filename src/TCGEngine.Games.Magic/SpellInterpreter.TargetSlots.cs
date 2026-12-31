// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The target slots of a spell whose sentences each name their own target ("Destroy target land. Into the Maw of Hell deals
/// 13 damage to target creature.", "Target creature gets +1/+1 until end of turn.$Target creature gets +1/+1 until end of
/// turn."). A chosen target is stored in its channel (card, stack item or player) in slot order, so an instruction written for
/// "its" target reads index 0 of a channel that may already hold an earlier sentence's target. <see cref="Bind"/> wraps the
/// instructions of a later sentence in <see cref="TargetSlotEffect"/>, which resolves them against their own slots only
/// (CR 115.1, 608.2b).
/// </summary>
internal static partial class TargetSlots
{
    internal enum Channel { Card, Stack, Player, CardOrPlayer, Unsupported }

    internal static Channel ChannelOf(ITargetSpec spec) => spec switch
    {
        StackTargetSpec => Channel.Stack,
        PlayerTargetSpec => Channel.Player,
        DamageTargetSpec { CreaturesOnly: true } => Channel.Card,
        DamageTargetSpec => Channel.CardOrPlayer,
        DividedDamageTargetSpec or DividedDamageAmongSpec or DividedCountersAmongSpec or OneOrTwoDamageTargetsSpec or UpToTargetsSpec => Channel.Unsupported,
        _ when UpToOneTarget.Is(spec) || spec is EntryPermanentTargetSpec { UpToOne: true } => Channel.Unsupported,
        _ => Channel.Card,
    };

    /// <summary>Instructions that act on their target(s) and nothing else, so they resolve the same in a slot view.</summary>
    private static bool ResolvesInSlotView(IEffect effect) => effect is ModifyStatsEffect or GrantKeywordUntilEndOfTurnEffect
        or DestroyEffect or ExileEffect or TapTargetEffect or UntapTargetEffect or AddCounterEffect or CannotBlockUntilEndOfTurnEffect
        or CannotBeBlockedThisTurnEffect or RegenerateTargetEffect or DamageTargetEffect or SkipTargetsNextUntapEffect
        or DamageTargetControllerEffect or ChangeLifeEffect { Who: null } or DrawCardsEffect { Who: null } or DamagePlayerEffect { Who: null } or GoadEffect;

    /// <summary>
    /// The program's instructions with each later sentence's instructions bound to its own target slots, or null when a slot
    /// cannot be told apart (two "any target" slots, an optional slot) or an instruction needs the resolution's own handling.
    /// </summary>
    /// <param name="marks">Where each sentence's instructions start and the slot window they act on (-1: before any target).</param>
    internal static List<IEffect>? Bind(List<IEffect> effects, IReadOnlyList<ITargetSpec> targets,
        IReadOnlyList<(int EffectStart, int Window)> marks, IReadOnlyList<(int SlotStart, int SlotCount)> windows)
    {
        if (targets.Count <= 1) return effects;
        var channels = targets.Select(ChannelOf).ToArray();
        // A player or "any target" slot beside other slots is not offered or validated (MagicRules.ValidateTargets takes a
        // player only as the one target of a spell).
        if (channels.Any(channel => channel is Channel.Unsupported or Channel.Player or Channel.CardOrPlayer)) return null;
        var bound = new List<IEffect>();
        for (var mark = 0; mark < marks.Count; mark++)
        {
            var start = marks[mark].EffectStart;
            var end = mark + 1 < marks.Count ? marks[mark + 1].EffectStart : effects.Count;
            if (end <= start) continue;
            var group = effects.GetRange(start, end - start);
            if (marks[mark].Window < 0)
            {
                bound.AddRange(group);
                continue;
            }
            var (slot, count) = windows[marks[mark].Window];
            if (!NeedsView(channels, slot, count, group))
            {
                bound.AddRange(group);
                continue;
            }
            if (!group.All(ResolvesInSlotView)) return null;
            bound.Add(new TargetSlotEffect(slot, count, group));
        }
        return bound;
    }

    // A window needs its own view when an earlier slot may share one of its channels, or when an "any target" damage
    // instruction must see its one spec (DamageTargetEffect deals to a player only for a single damage or player spec).
    private static bool NeedsView(Channel[] channels, int slot, int count, List<IEffect> group)
    {
        for (var at = slot; at < slot + count; at++)
            for (var before = 0; before < at; before++)
                if (Shares(channels[before], channels[at])) return true;
        return group.Any(effect => effect is DamageTargetEffect)
            && channels.Skip(slot).Take(count).Any(channel => channel is Channel.Player or Channel.CardOrPlayer);
    }

    private static bool Shares(Channel first, Channel second) =>
        first == second || first == Channel.CardOrPlayer && second is Channel.Card or Channel.Player
        || second == Channel.CardOrPlayer && first is Channel.Card or Channel.Player;

    // "... deals 3 damage to any target and you gain 3 life", "... and 2 damage to you", "... and 2 damage to that creature's
    // controller": the second half of one damage sentence.
    [GeneratedRegex(@"(?:\A|\s)and (?:you gain (?<gain>\d+|a|an|one|two|three|four|five|six|seven|eight|nine|ten) life|(?<n>\d+|a|an|one|two|three|four|five|six|seven|eight|nine|ten) damage to (?<who>you|that creature's controller|that permanent's controller|its controller))\z", RegexOptions.CultureInvariant)]
    internal static partial Regex DamageTail();
}

/// <summary>The instructions of one sentence, resolved against its own target slots (<see cref="TargetSlots"/>).</summary>
internal sealed class TargetSlotEffect(int slot, int count, IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal int Slot { get; } = slot;
    internal int Count { get; } = count;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => FormattableString.Invariant($"slot:{Slot}:{Count}:") + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => string.Join(" and ", Inner.Select(effect => effect.Describe()));

    public override void Resolve(EffectContext context)
    {
        var resolution = context.Resolution;
        var specs = resolution.Ability.Targets;
        // An "any target" slot stores a card or a player; with one such slot, the card count says which it was.
        var cardOnly = specs.Count(spec => TargetSlots.ChannelOf(spec) == TargetSlots.Channel.Card);
        var anyIsCard = resolution.Targets.Count > cardOnly;
        var cards = new List<CardInstanceId>();
        var stack = new List<StackItemId>();
        var players = new List<PlayerId>();
        int card = 0, item = 0, player = 0;
        for (var at = 0; at < specs.Count && at < Slot + Count; at++)
        {
            var channel = TargetSlots.ChannelOf(specs[at]);
            if (channel == TargetSlots.Channel.CardOrPlayer) channel = anyIsCard ? TargetSlots.Channel.Card : TargetSlots.Channel.Player;
            var mine = at >= Slot;
            switch (channel)
            {
                case TargetSlots.Channel.Stack:
                    if (mine) stack.Add(item < resolution.StackTargets.Count ? resolution.StackTargets[item] : default);
                    item++;
                    break;
                case TargetSlots.Channel.Player:
                    if (mine) players.Add(player < resolution.PlayerTargets.Count ? resolution.PlayerTargets[player] : PlayerId.None);
                    player++;
                    break;
                default:
                    if (mine) cards.Add(card < resolution.Targets.Count && !resolution.IsLostTarget(resolution.Targets[card]) ? resolution.Targets[card] : default);
                    card++;
                    break;
            }
        }
        var view = new ActivatedAbility(resolution.Ability.Id, resolution.Ability.Name, resolution.Ability.Costs,
            specs.Skip(Slot).Take(Count).ToArray(), Inner, resolution.Ability.Text);
        var one = new AbilityResolution(resolution.Id, view, resolution.Source, resolution.Controller, cards,
            resolution.ChosenModes, stack, players)
        {
            TriggerObject = resolution.TriggerObject, EventController = resolution.EventController,
        };
        var each = new EffectContext(context.State, context.Controller, one, context.Runtime);
        foreach (var effect in Inner) EffectExecutor.Execute(effect, each);
        foreach (var line in one.Log) context.Log(line);
    }
}

/// <summary>"... and 2 damage to that creature's controller": damage to the controller of the instruction's target permanent.</summary>
internal sealed class DamageTargetControllerEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"damage_target_controller:{Amount}");
    public override string Describe() => FormattableString.Invariant($"deal {Amount} damage to that permanent's controller");

    public override void Resolve(EffectContext context)
    {
        // The controller as the permanent last existed on the battlefield if it has left since (CR 608.2h).
        if (context.Resolution.Targets is not [var target, ..] || !target.IsValid
            || context.State.Cards.TryGet(target) is not { } permanent || !permanent.Controller.IsValid) return;
        var dealt = context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, permanent.Controller, Amount));
        if (dealt > 0) context.Log($"Deal {dealt} damage to {permanent.Controller}.");
    }
}
