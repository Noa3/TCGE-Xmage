// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Bloodthirst N (CR 702.54): "If an opponent was dealt damage this turn, this permanent enters with N +1/+1 counters on
/// it." The players dealt damage this turn are module state (snapshotted like Raid), recorded by ApplyPlayerDamage and
/// cleared when the next turn begins; the counters are a replacement applied by PrintedEntryCounters.
/// </summary>
public sealed partial class MagicRules
{
    private const string DamagedPlayerPrefix = "magic.damaged-this-turn:";
    private readonly HashSet<PlayerId> _damagedPlayers = new();

    // Whirling Dervish: the sources that dealt damage to an opponent this turn (CR 603.4 reads
    // the same fact at trigger and at resolution), recorded by ApplyPlayerDamage with the
    // damaged players and snapshotted beside them.
    private const string DealtToOpponentPrefix = "magic.dealt-to-opponent-this-turn:";
    private readonly HashSet<CardInstanceId> _dealtDamageToOpponent = new();

    [GeneratedRegex(@"\ABloodthirst (?<n>\d+)(?: \(If an opponent was dealt damage this turn, this creature enters(?: the battlefield)? with (?:a|an|one|two|three|four|five|six|\d+) \+1/\+1 counters? on it\.\))?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex BloodthirstLine();

    internal static int? ReadBloodthirst(string line) =>
        BloodthirstLine().Match(line.Trim()) is { Success: true } match
        && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 100
            ? n : null;

    internal static int? BloodthirstOf(CardDefinition definition) =>
        !definition.OracleText.Contains("Bloodthirst ", StringComparison.Ordinal) ? null
            : definition.OracleText.Split('$').Select(ReadBloodthirst).FirstOrDefault(n => n is not null);

    private bool AnOpponentWasDealtDamageThisTurn(MatchState state, PlayerId player) =>
        _damagedPlayers.Any(damaged => damaged != player && state.OpponentsOf(player).Any(opponent => opponent.Id == damaged));

    private void RecordPlayerDamaged(MatchState state, PlayerId player, int amount)
    {
        if (amount <= 0) return;
        _damagedPlayers.Add(player);
        // Simulacrum reads the amount of damage dealt to its controller this turn.
        var resources = state.Player(player).Resources;
        resources.Set(SimulacrumEffect.DamageDealtTurnKey, resources[SimulacrumEffect.DamageDealtTurnKey] + amount);
    }

    private void RecordDealtDamageToOpponent(MatchState state, PlayerDamage damage)
    {
        if (damage.Amount <= 0 || !damage.Source.IsValid) return;
        if (state.Cards.TryGet(damage.Source) is not { } source) return;
        if (state.OpponentsOf(source.Controller).Any(opponent => opponent.Id == damage.Target))
            _dealtDamageToOpponent.Add(damage.Source);
    }

    // "Whenever ~ deals [combat] damage to a player/an opponent": the source's own triggers, with the damaged player as "that player".
    private void CollectPlayerDamageTriggers(MatchState state, IEffectRuntime runtime, PlayerDamage damage)
    {
        if (damage.Amount <= 0 || state.Cards.TryGet(damage.Source) is not { } source) return;
        // A leading Class band condition gates the trigger without changing its family: the
        // collector's predicates look at the damage condition behind it.
        static bool HasDamageCondition(TriggeredAbility ability, Func<DealtDamageToPlayerCondition, bool> test) =>
            ability.Conditions.OfType<DealtDamageToPlayerCondition>().FirstOrDefault() is { } condition && test(condition);
        var own = !source.IsFaceDown && state.Cards.GetDefinition(source.Id).OracleText.Contains(" damage to a", StringComparison.Ordinal)
            ? _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer, "dealt damage to a player",
                [source.Id], (definition, ability) => PlayerDamageTriggers.Supports(definition, ability)
                    && HasDamageCondition(ability, condition => !condition.Watcher && !condition.Attached)).Where(p => p.Source == source.Id)
            : [];
        // "Whenever a creature you control deals combat damage to a player": the damage source's controller's watchers.
        var watchers = damage.IsCombat && source.Zone.Kind == ZoneKind.Battlefield
            ? _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer, "a creature you control dealt combat damage to a player",
                [source.Id], (definition, ability) => PlayerDamageTriggers.Supports(definition, ability)
                    && HasDamageCondition(ability, condition => condition.Watcher && !condition.AnyCreature), controller: source.Controller)
            : [];
        // "Whenever a creature deals combat damage to one of your opponents, its controller may draw a card."
        // (Edric): any creature's hit counts for every watcher, so this scan is not controller-filtered;
        // the AnyCreature condition keeps it disjoint from the watcher scan above.
        var edricWatchers = damage.IsCombat && source.Zone.Kind == ZoneKind.Battlefield
            ? _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer, "a creature dealt combat damage to an opponent",
                [source.Id], (definition, ability) => PlayerDamageTriggers.Supports(definition, ability)
                    && HasDamageCondition(ability, condition => condition.AnyCreature))
            : [];
        // "Whenever equipped/enchanted creature deals damage to a player": the permanents attached to the damage source.
        var attached = source.Zone.Kind == ZoneKind.Battlefield && state.Battlefields.Any(permanent => permanent.AttachedTo == source.Id)
            ? _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer, "the creature it is attached to dealt damage to a player",
                [source.Id], (definition, ability) => PlayerDamageTriggers.Supports(definition, ability)
                    && HasDamageCondition(ability, condition => condition.Attached))
            : [];
        // "Whenever an opponent is dealt noncombat damage" / "Whenever a source you control deals
        // noncombat damage to an opponent": the damage event is noncombat and the target is an
        // opponent of the watcher's controller.
        var noncombatSource = !damage.IsCombat
            ? _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer, "a source you control dealt noncombat damage to an opponent",
                [source.Id], (definition, ability) => PlayerDamageTriggers.SupportsNoncombat(definition, ability, sourceControlled: true))
            : [];
        var noncombatWatchers = !damage.IsCombat
            ? _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer, "an opponent was dealt noncombat damage",
                [source.Id], (definition, ability) => PlayerDamageTriggers.SupportsNoncombat(definition, ability, sourceControlled: false))
            : [];
        // "Whenever a source an opponent controls deals damage to you, if ~ is untapped, you may draw a card." (Farsight Mask)
        var opponentSourceToYou = damage.Amount > 0
            ? _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer, "an opponent source dealt damage to you",
                [damage.Source], (definition, ability) => PlayerDamageTriggers.SupportsOpponentSourceDamageToYou(definition, ability),
                controller: damage.Target)
            : [];
        // "Whenever a creature deals damage to you, destroy it." (Dread, No Mercy)
        var sourceToYou = damage.Amount > 0
            ? _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer, "a creature dealt damage to you",
                [damage.Source], (definition, ability) => PlayerDamageTriggers.SupportsSourceDamageToYouDestroy(definition, ability),
                controller: damage.Target)
            : [];
        // "Whenever ~ deals damage": damage to a player is one of its events too.
        DispatchDamageEvent(state, runtime, source.Id, null, damage.Amount, damage.IsCombat);
        foreach (var pending in own.Concat(watchers).Concat(attached).Concat(edricWatchers))
        {
            var condition = pending.Ability.Conditions.OfType<DealtDamageToPlayerCondition>().Single();
            if (condition.Combat && !damage.IsCombat
                || condition.Opponent && (damage.Target == pending.Controller
                    || !state.OpponentsOf(pending.Controller).Any(opponent => opponent.Id == damage.Target))) continue;
            _waitingTriggers.Add(EventAmount.With(pending, damage.Amount) with { EventController = new EventController(damage.Target, damage.Source) });
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        foreach (var pending in noncombatSource)
        {
            if (damage.Controller != pending.Controller
                || damage.Target == pending.Controller
                || !state.OpponentsOf(pending.Controller).Any(opponent => opponent.Id == damage.Target)) continue;
            _waitingTriggers.Add(EventAmount.With(pending, damage.Amount) with { EventController = new EventController(damage.Target, damage.Source) });
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        foreach (var pending in noncombatWatchers)
        {
            if (damage.Target == pending.Controller
                || !state.OpponentsOf(pending.Controller).Any(opponent => opponent.Id == damage.Target)) continue;
            _waitingTriggers.Add(EventAmount.With(pending, damage.Amount) with { EventController = new EventController(damage.Target, damage.Source) });
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        foreach (var pending in sourceToYou)
        {
            if (damage.Target != pending.Controller) continue;
            _waitingTriggers.Add(EventAmount.With(pending, damage.Amount) with { EventController = new EventController(damage.Target, damage.Source) });
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        foreach (var pending in opponentSourceToYou)
        {
            if (damage.Target != pending.Controller) continue;
            var srcCtrl = state.Cards.TryGet(damage.Source) is { } ds ? ds.Controller : damage.Controller;
            if (!state.OpponentsOf(pending.Controller).Any(o => o.Id == srcCtrl)) continue;
            _waitingTriggers.Add(EventAmount.With(pending, damage.Amount) with { EventController = new EventController(damage.Target, damage.Source) });
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        // Emblems (CR 114): Lolth's "opponent is dealt combat damage ... lost less than N life
        // this turn" emblems of the damage source's controller watch the same hits, gated on
        // the damaged opponent's life lost this turn (checked again on resolution).
        if (damage.IsCombat && source.Zone.Kind == ZoneKind.Battlefield)
            foreach (var emblemId in state.Zone(ZoneId.Of(ZoneKind.CommandZone, source.Controller)).Order.ToArray())
            {
                var emblemDef = state.Cards.GetDefinition(emblemId);
                if (!Emblems.IsEmblem(emblemDef)) continue;
                foreach (var ability in _pool.GetTriggeredAbilities(emblemDef)
                             .Where(ability => ability.Trigger == TriggerType.OnDealtDamageToPlayer
                                 && ability.Conditions.OfType<OpponentLostLessThanCondition>().FirstOrDefault() is { } condition
                                 && state.Player(damage.Target).Resources[InterveningIfGate.LifeLostTurnKey] < condition.Threshold))
                {
                    var pending = new TriggerEngine.Pending
                    {
                        Id = FormattableString.Invariant($"{ability.Trigger}:{emblemId}:{_triggers.NextSequence++}"),
                        Ability = ability, Source = emblemId, Controller = source.Controller, Reason = "an opponent was dealt combat damage",
                        Targets = ability.Targets,
                    };
                    _waitingTriggers.Add(EventAmount.With(pending, damage.Amount) with { EventController = new EventController(damage.Target, damage.Source) });
                    runtime.Log($"{source.Controller} has a waiting trigger: {ability.Name}");
                }
            }
        // Emblems (CR 114): "Whenever a creature you control deals combat damage to a player, ..."
        // emblems of the damage source's controller watch their creature's hits the same way.
        if (damage.IsCombat && source.Zone.Kind == ZoneKind.Battlefield)
            foreach (var emblemId in state.Zone(ZoneId.Of(ZoneKind.CommandZone, source.Controller)).Order.ToArray())
            {
                var emblemDef = state.Cards.GetDefinition(emblemId);
                if (!Emblems.IsEmblem(emblemDef)) continue;
                foreach (var ability in _pool.GetTriggeredAbilities(emblemDef)
                             .Where(ability => ability.Trigger == TriggerType.OnDealtDamageToPlayer
                                 && ability.Conditions.OfType<DealtDamageToPlayerCondition>().FirstOrDefault() is { Watcher: true, AnyCreature: false, Combat: true } watcherCondition
                                 && (!watcherCondition.Opponent || state.OpponentsOf(source.Controller).Any(opponent => opponent.Id == damage.Target))))
                {
                    var pending = new TriggerEngine.Pending
                    {
                        Id = FormattableString.Invariant($"{ability.Trigger}:{emblemId}:{_triggers.NextSequence++}"),
                        Ability = ability, Source = emblemId, Controller = source.Controller, Reason = "a creature you control dealt combat damage to a player",
                        Targets = ability.Targets,
                    };
                    _waitingTriggers.Add(EventAmount.With(pending, damage.Amount) with { EventController = new EventController(damage.Target, damage.Source) });
                    runtime.Log($"{source.Controller} has a waiting trigger: {ability.Name}");
                }
            }
    }

    private static string DamagedPlayerKey(PlayerId player) => FormattableString.Invariant($"{DamagedPlayerPrefix}{player.Value}");

    private void CaptureDamagedPlayers(IDictionary<string, long> counters)
    {
        foreach (var player in _damagedPlayers) counters.Add(DamagedPlayerKey(player), 1);
    }

    private void CaptureDealtDamageToOpponent(IDictionary<string, long> counters)
    {
        foreach (var source in _dealtDamageToOpponent)
            counters.Add(FormattableString.Invariant($"{DealtToOpponentPrefix}{source.Value}"), 1);
    }

    private void RestoreDealtDamageToOpponent(IReadOnlyDictionary<string, long> counters)
    {
        _dealtDamageToOpponent.Clear();
        foreach (var pair in counters)
            if (pair.Key.StartsWith(DealtToOpponentPrefix, StringComparison.Ordinal) && pair.Value == 1
                && int.TryParse(pair.Key.AsSpan(DealtToOpponentPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                _dealtDamageToOpponent.Add(new CardInstanceId(id));
    }

    private void RestoreDamagedPlayers(IReadOnlyDictionary<string, long> counters)
    {
        _damagedPlayers.Clear();
        foreach (var pair in counters)
            if (pair.Key.StartsWith(DamagedPlayerPrefix, StringComparison.Ordinal) && pair.Value == 1
                && int.TryParse(pair.Key.AsSpan(DamagedPlayerPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                _damagedPlayers.Add(new PlayerId(id));
    }
}
