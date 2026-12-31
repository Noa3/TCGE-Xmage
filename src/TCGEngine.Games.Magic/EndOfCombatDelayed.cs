// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The delayed triggered abilities "at end of combat" (CR 603.7, 511.2): "sacrifice it at end of combat", "destroy it at end of
/// combat", "return it to its owner's hand at end of combat" (the source), "destroy that creature at end of combat" (the creature
/// it dealt combat damage to) and myriad's "exile the tokens at end of combat" (CR 702.116a). Each is created as the ability that
/// says it resolves, triggers as the next end of combat step begins (CR 603.7b, 511.2), is put on the stack by its controller in
/// APNAP order with the step's other triggers (CR 603.3b) and resolves there - it can be responded to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Before, these were done directly</b>, without the stack, the moment combat ended (a mark on the permanent, read as the
/// postcombat main phase began; myriad's token exile among them, on purpose, as "the module's other end-of-combat actions").
/// </para>
/// <para>
/// <b>The record.</b> The controller of the creating ability controls the delayed ability (CR 603.7d) and keeps the record in
/// <see cref="PlayerState.Delayed"/> (part of every snapshot): <see cref="Kind"/>, the step <see cref="Step"/> (no phase name,
/// so the legacy delayed executor never fires it), the source card's id as the amount and, as the detail, the delayed ability's
/// id - the source's definition, the action and the creating resolution's id. The objects it refers to carry the tag
/// <see cref="ObjectTagPrefix"/> with that resolution and action; the tag is retired when the object leaves the battlefield, so a
/// card that returns is a new object the ability does not touch (CR 400.7, 603.7c), and the ability still triggers and resolves
/// with nothing to do when its objects are gone.
/// </para>
/// <para>
/// <b>Which abilities create them</b> is the list of readers in code: <see cref="EndOfCombatActions.Read"/> (sacrifice, destroy,
/// return the source), <see cref="CreatureDamageTriggers"/> ("destroy that creature at end of combat") and
/// <see cref="MyriadEffect"/>. A record is accepted only when its source's definition has such an ability
/// (<see cref="Creates"/>). Lowland Basilisk's and Cockatrice's older block-bound destruction keeps its own binding
/// (MagicRules.BasiliskCombat.cs) and triggers at the same moment.
/// </para>
/// </remarks>
internal static class EndOfCombatDelayed
{
    /// <summary>The kind of the controller's delayed-ability record.</summary>
    internal const string Kind = "magic.end-of-combat";

    /// <summary>The record's step: not a phase name, so the legacy delayed executor (FireDelayedEffects) never fires it.</summary>
    internal const string Step = "EndOfCombat";

    /// <summary>Marks an object a delayed ability refers to: the creating resolution's id and the action.</summary>
    internal const string ObjectTagPrefix = "magic.end-of-combat.object:";

    private const string IdMarker = ":end-of-combat-delayed:";

    internal const string Sacrifice = "sacrifice";
    internal const string Destroy = "destroy";
    internal const string Return = "return";
    internal const string DestroyThatCreature = "destroy-that-creature";
    internal const string ReturnThatCreature = "return-that-creature";
    internal const string ExileTokens = "exile-tokens";
    internal const string ExileReturn = "exile-return";

    private static readonly IReadOnlyDictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Sacrifice] = "At end of combat, sacrifice it.",
        [Destroy] = "At end of combat, destroy it.",
        [Return] = "At end of combat, return it to its owner's hand.",
        [DestroyThatCreature] = "At end of combat, destroy that creature.",
        [ReturnThatCreature] = "At end of combat, return that creature to its owner's hand.",
        [ExileTokens] = "At end of combat, exile the tokens.",
        [ExileReturn] = "At end of combat, exile it and up to one creature that saddled it this turn, then return those cards to the battlefield under their owner's control.",
    };

    internal sealed record Binding(string DefinitionId, string Action, long Resolution);

    internal static string ObjectTag(long resolution, string action) =>
        string.Create(CultureInfo.InvariantCulture, $"{ObjectTagPrefix}{resolution}:{action}");

    /// <summary>The resolution and action a saved object mark names, or null when it is not one this module writes.</summary>
    internal static (long Resolution, string Action)? ParseObjectTag(string tag)
    {
        if (!tag.StartsWith(ObjectTagPrefix, StringComparison.Ordinal)) return null;
        var rest = tag[ObjectTagPrefix.Length..];
        var colon = rest.IndexOf(':');
        if (colon <= 0 || !long.TryParse(rest[..colon], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) || resolution <= 0
            || !Texts.ContainsKey(rest[(colon + 1)..]) || ObjectTag(resolution, rest[(colon + 1)..]) != tag)
            return null;
        return (resolution, rest[(colon + 1)..]);
    }

    internal static string AbilityId(string definitionId, string action, long resolution) =>
        string.Create(CultureInfo.InvariantCulture, $"{definitionId}{IdMarker}{action}:{resolution}");

    internal static Binding? Parse(string? abilityId)
    {
        if (abilityId is null || abilityId.IndexOf(IdMarker, StringComparison.Ordinal) is not (> 0 and var cut)) return null;
        var rest = abilityId[(cut + IdMarker.Length)..];
        var colon = rest.LastIndexOf(':');
        if (colon <= 0 || !Texts.ContainsKey(rest[..colon])
            || !long.TryParse(rest[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) || resolution <= 0)
            return null;
        var binding = new Binding(abilityId[..cut], rest[..colon], resolution);
        return AbilityId(binding.DefinitionId, binding.Action, binding.Resolution) == abilityId ? binding : null;
    }

    internal static bool IsRecord(DelayedEffect effect) => effect.Kind == Kind;

    internal static bool IsTrigger(ICardAbility? ability) =>
        ability is TriggeredAbility { Trigger: TriggerType.OnEndOfCombat, Effects: [Instruction instruction] } trigger
        && Parse(trigger.Id) is { } binding && binding.Action == instruction.Action && binding.Resolution == instruction.Resolution
        && Texts[binding.Action] == trigger.Text;

    /// <summary>
    /// Creates the delayed ability as the ability that says it resolves (CR 603.7a): the record for its controller, and the mark
    /// on each object it refers to that is on the battlefield now.
    /// </summary>
    /// <remarks>
    /// The record is bound to its source's definition, which <see cref="Creates"/> reads as the end of combat step begins: only
    /// a creator in the resolving ability's own instruction list can be bound that way. A nested or granted creator is refused
    /// before the match (<see cref="UnboundCreators"/>, DeckAuditor); should one still resolve, it is diagnosed here - logged,
    /// and no record is made - instead of breaking the end of combat step later (second review, N4).
    /// </remarks>
    internal static void Schedule(EffectContext ctx, string action, IEnumerable<CardInstance> objects)
    {
        if (!ctx.Resolution.Ability.Effects.Any(effect => CreatedAction(effect) == action))
        {
            ctx.Log($"{ctx.Resolution.Ability.Name}: this end of combat ability cannot be created exactly here, so it is not created.");
            return;
        }
        var resolution = ctx.Resolution.Id.Value;
        foreach (var card in objects.Where(card => card.Zone.Kind == ZoneKind.Battlefield))
            card.Tags.Add(ObjectTag(resolution, action));
        var source = ctx.Resolution.Source;
        var definitionId = ctx.State.Cards.TryGet(source)?.DefinitionId ?? DefinitionOf(ctx.Resolution.Ability.Id);
        ctx.State.Player(ctx.Controller).Delayed.Add(new DelayedEffect(Step, null, Kind, checked((int)source.Value),
            AbilityId(definitionId, action, resolution)));
    }

    /// <summary>The action an instruction creates a delayed "at end of combat" ability for, or null.</summary>
    internal static string? CreatedAction(object instruction) => instruction switch
    {
        EventObjectActionEffect { Action: "destroy-end-of-combat" } => DestroyThatCreature,
        PartnerEffect { Action: PartnerAction.DestroyAtEndOfCombat or PartnerAction.DestroyParticipantAtEndOfCombat } => DestroyThatCreature,
        PartnerEffect { Action: PartnerAction.ReturnAtEndOfCombat } => ReturnThatCreature,
        MyriadEffect => ExileTokens,
        FortuneChoiceEffect => ExileReturn,
        EndOfCombatSourceEffect source => source.Action,
        _ => null,
    };

    /// <summary>
    /// The "at end of combat" creators of a definition that <see cref="Creates"/> cannot bind (N4 of the second review): one
    /// nested inside another instruction (a choice, a "may", a mode) or inside an ability the card grants to another object.
    /// Such a card is refused before the match (DeckAuditor); none is in the catalogue today.
    /// </summary>
    internal static IReadOnlyList<string> UnboundCreators(MagicCardPool pool, CardDefinition definition)
    {
        if (definition.OracleText.IndexOf("end of combat", StringComparison.OrdinalIgnoreCase) < 0
            && definition.OracleText.IndexOf("myriad", StringComparison.OrdinalIgnoreCase) < 0)
            return [];
        var unbound = new List<string>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var ability in pool.GetAbilities(definition))
            Walk(ability, ability is TriggeredAbility or ActivatedAbility ? ability.Effects : [], unbound, seen, 0);
        return unbound;
    }

    /// <summary>
    /// Every instruction under <paramref name="node"/>: a creator outside <paramref name="top"/> (the printed triggered or
    /// activated ability's own instruction list, the one <see cref="Creates"/> reads) is unbound; an ability nested in another
    /// object is granted to another object, so none of its creators is bound to this card.
    /// </summary>
    private static void Walk(object node, IReadOnlyList<IEffect> top, List<string> unbound, HashSet<object> seen, int depth)
    {
        if (depth > 10 || !seen.Add(node)) return;
        if (node is IEffect effect && CreatedAction(effect) is { } action && !top.Contains(effect))
            unbound.Add(action);
        for (var type = node.GetType(); type is not null && type != typeof(object); type = type.BaseType)
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public
                         | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
            {
                if (field.FieldType == typeof(string) || field.FieldType.IsPrimitive || field.FieldType.IsEnum) continue;
                var value = field.GetValue(node);
                foreach (var item in value is System.Collections.IEnumerable list and not string ? list.Cast<object?>() : [value])
                    if (item is ICardAbility granted)
                        Walk(granted, [], unbound, seen, depth + 1);
                    else if (item is IEffect)
                        Walk(item, top, unbound, seen, depth + 1);
                    else if (item is not null && item.GetType() is { IsClass: true, Namespace: "TCGEngine.Games.Magic" or "TCGEngine.Core" } holder
                        && holder != typeof(CardDefinition) && holder != typeof(MagicCardPool) && holder != typeof(MatchState))
                        Walk(item, top, unbound, seen, depth + 1);
            }
    }

    // A card's ability id begins with its definition id ("<definition>:trigger0").
    private static string DefinitionOf(string abilityId) => abilityId.IndexOf(':') is > 0 and var cut ? abilityId[..cut] : abilityId;

    /// <summary>A departed object is a new object: no delayed ability refers to it any more (CR 400.7).</summary>
    internal static void ForgetObject(CardInstance card) =>
        card.Tags.RemoveWhere(tag => tag.StartsWith(ObjectTagPrefix, StringComparison.Ordinal));

    /// <summary>The delayed ability as it triggers, from its source's definition; null when that definition creates no such ability.</summary>
    internal static TriggeredAbility? Trigger(MagicCardPool pool, Binding binding) =>
        (pool.Find(binding.DefinitionId) ?? pool.RuntimeTokenDefinitionOf(binding.DefinitionId)) is { } definition
        && Creates(pool, definition, binding.Action)
            ? new TriggeredAbility(AbilityId(definition.Id, binding.Action, binding.Resolution), definition.Name, TriggerType.OnEndOfCombat,
                [], [], [new Instruction(binding.Action, binding.Resolution)], Texts[binding.Action], needsOnBattlefield: false, step: string.Empty)
            : null;

    /// <summary>The registered stack ability for a saved id and text (a snapshot's waiting trigger or stack object).</summary>
    internal static TriggeredAbility? Find(MagicCardPool pool, string id, string text) =>
        Parse(id) is { } binding && Texts[binding.Action] == text ? Trigger(pool, binding) : null;

    /// <summary>Whether a printed ability of this definition creates this delayed ability.</summary>
    internal static bool Creates(MagicCardPool pool, CardDefinition definition, string action) =>
        pool.GetAbilities(definition).Any(ability => (ability switch
        {
            TriggeredAbility trigger => trigger.Effects,
            ActivatedAbility activated => activated.Effects,
            _ => [],
        }).Any(effect => action switch
        {
            DestroyThatCreature => effect is EventObjectActionEffect { Action: "destroy-end-of-combat" }
                or PartnerEffect { Action: PartnerAction.DestroyAtEndOfCombat or PartnerAction.DestroyParticipantAtEndOfCombat },
            ReturnThatCreature => effect is PartnerEffect { Action: PartnerAction.ReturnAtEndOfCombat },
            ExileTokens => effect is MyriadEffect,
            ExileReturn => effect is FortuneChoiceEffect,
            _ => effect is EndOfCombatSourceEffect source && source.Action == action,
        }));

    /// <summary>The delayed ability's effect: the action on each object it refers to that is still that object.</summary>
    internal sealed class Instruction(string action, long resolution) : EffectComponent
    {
        internal string Action { get; } = action;
        internal long Resolution { get; } = resolution;
        public override string Id => "end-of-combat-delayed:" + Action;
        public override string Describe() => Texts[Action];

        public override void Resolve(EffectContext ctx)
        {
            var tag = ObjectTag(Resolution, Action);
            var objects = ctx.State.Battlefields.Where(card => card.Tags.Contains(tag)).ToArray();
            foreach (var card in objects) card.Tags.Remove(tag);
            switch (Action)
            {
                case Sacrifice:
                    // CR 701.17a: a player sacrifices only a permanent they control.
                    var controlled = objects.Where(card => card.Controller == ctx.Controller).Select(card => card.Id).ToArray();
                    if (controlled.Length > 0) Sacrifices.Together(ctx.Runtime, controlled);
                    break;
                case Destroy or DestroyThatCreature:
                    foreach (var card in objects) ctx.Runtime.DestroyPermanent(card.Id, ctx.Resolution.Ability.Name);
                    break;
                case Return or ReturnThatCreature:
                    foreach (var card in objects) ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
                    break;
                case ExileReturn:
                    // Fortune, Loyal Steed: exile them all, then return those cards to the battlefield.
                    foreach (var card in objects) ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
                    foreach (var card in objects)
                        if (card.Zone.Kind == ZoneKind.Exile) ctx.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
                    break;
                default:
                    foreach (var card in objects) ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
                    break;
            }
        }
    }
}

public sealed partial class MagicRules
{
    /// <summary>Why an "at end of combat" ability waits (the same words as Basilisk's).</summary>
    private const string EndOfCombatReason = BasiliskEndReason;

    /// <summary>
    /// CR 511.2, 603.7b: every "at end of combat" delayed ability triggers as the end of combat step begins; the records made
    /// before it began are used up, and a record made during the step waits for the next end of combat step.
    /// </summary>
    private void CollectEndOfCombatDelayedTriggers(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            var due = player.Delayed.Where(EndOfCombatDelayed.IsRecord).ToArray();
            if (due.Length == 0) continue;
            player.Delayed.RemoveAll(EndOfCombatDelayed.IsRecord);
            // CR 800.4a: the abilities of a player who left the game cease to exist.
            if (player.HasLost) continue;
            foreach (var record in due)
            {
                // Never thrown from inside a priority pass (second review, N4): a record no definition creates - refused at
                // admission (DeckAuditor) and at restore - is diagnosed and dropped.
                if (EndOfCombatDelayed.Parse(record.Detail) is not { } binding || EndOfCombatDelayed.Trigger(_pool, binding) is not { } ability)
                {
                    runtime.Log($"{player.DisplayName}'s end of combat ability is no longer bound to its source, so it does not trigger.");
                    continue;
                }
                var source = new CardInstanceId(record.Amount);
                _waitingTriggers.Add(new TriggerEngine.Pending
                {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{source}:{_triggers.NextSequence++}"),
                    Ability = ability, Source = source, Controller = player.Id, Reason = EndOfCombatReason,
                });
                runtime.Log($"{player.Id} has a waiting trigger: {ability.Name}");
            }
        }
    }

    /// <summary>
    /// A saved "at end of combat" record, waiting ability or stack object belongs to a definition that creates it, waits only as
    /// the end of combat step begins and is on the stack only in that step; marks are only on permanents. Both ways (second
    /// review, N3): every mark belongs to a record, a waiting ability or a stack object with its resolution and action; the mark
    /// of a "sacrifice / destroy / return it" ability is on its source only, and that source - while on the battlefield - is an
    /// object of a definition that creates the ability; myriad's mark is on tokens only.
    /// </summary>
    private bool TryValidateEndOfCombatDelayedSnapshot(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting,
        out string? error)
    {
        error = "The snapshot contains an invalid delayed end of combat ability.";
        var abilityCounter = state.ModuleCounters.GetValueOrDefault(AbilityCounter);
        bool ValidBinding(EndOfCombatDelayed.Binding? binding) => binding is not null && binding.Resolution < abilityCounter
            && EndOfCombatDelayed.Trigger(_pool, binding) is not null;
        bool LivePlayer(int id) => state.Players.Any(player => player.Id == id && !player.HasLost) && state.TurnOrder.Contains(id);
        // A duplicate card row is refused by the snapshot's own checks with its own sentence; here the first row stands for its id.
        var cards = state.Cards.GroupBy(card => card.Id).ToDictionary(group => group.Key, group => group.First());
        // The binding of each record, waiting ability and stack object, with its source card.
        var sources = new Dictionary<(long Resolution, string Action), long>();
        bool Bind(EndOfCombatDelayed.Binding? binding, long source)
        {
            if (!ValidBinding(binding)) return false;
            var key = (binding!.Resolution, binding.Action);
            if (sources.TryGetValue(key, out var known) && known != source) return false;
            sources[key] = source;
            // A source on the battlefield that carries its own mark is acted on: it must be an object of a definition that creates
            // the ability (its printed face, or a face or copy showing a definition that creates it as well).
            return !cards.TryGetValue(source, out var card) || card.Zone != ZoneId.Battlefield
                || !card.Tags.Contains(EndOfCombatDelayed.ObjectTag(binding.Resolution, binding.Action))
                || card.DefinitionId == binding.DefinitionId
                || (_pool.Find(card.DefinitionId) ?? _pool.RuntimeTokenDefinitionOf(card.DefinitionId)) is { } shown
                    && EndOfCombatDelayed.Creates(_pool, shown, binding.Action);
        }
        foreach (var player in state.Players)
            foreach (var record in player.Delayed.Where(EndOfCombatDelayed.IsRecord))
                if (record.Step != EndOfCombatDelayed.Step || record.OnTurnNumber is not null || record.Amount <= 0
                    || record.Amount >= state.NextCardId || !Bind(EndOfCombatDelayed.Parse(record.Detail), record.Amount)) return false;
        var inEndOfCombatStep = state.Phase == nameof(MagicPhase.Combat)
            && ParsePhaseContext(state.PhaseContextJson ?? "") is MagicCombatContext { Current: CombatStep.EndOfCombatPriority };
        foreach (var pending in waiting.Where(pending => EndOfCombatDelayed.IsTrigger(pending.Ability)))
            if (!inEndOfCombatStep || pending.Source.Value <= 0 || pending.Source.Value >= state.NextCardId
                || !LivePlayer(pending.Controller.Value) || pending.Reason != EndOfCombatReason || pending.Targets.Count != 0
                || pending.EventSubjects.Count != 0 || pending.TriggerObject is not null || pending.EventController is not null
                || pending.TargetDecisionId is not null || !Bind(EndOfCombatDelayed.Parse(pending.Ability.Id), pending.Source.Value)) return false;
        foreach (var entry in state.Stack)
            if (ParseCardAbility(entry.AbilityJson) is { } ability && EndOfCombatDelayed.IsTrigger(ability)
                && (!inEndOfCombatStep || entry.Kind != StackItemKind.TriggeredAbility || entry.SourceCard <= 0
                    || !LivePlayer(entry.Controller.Value) || !Bind(EndOfCombatDelayed.Parse(ability.Id), entry.SourceCard))) return false;
        foreach (var card in state.Cards)
            foreach (var tag in card.Tags.Where(tag => tag.StartsWith(EndOfCombatDelayed.ObjectTagPrefix, StringComparison.Ordinal)))
            {
                if (card.Zone != ZoneId.Battlefield || EndOfCombatDelayed.ParseObjectTag(tag) is not { } mark
                    || !sources.TryGetValue(mark, out var source)) return false;
                if (mark.Action is EndOfCombatDelayed.Sacrifice or EndOfCombatDelayed.Destroy or EndOfCombatDelayed.Return
                    ? card.Id != source : mark.Action == EndOfCombatDelayed.ExileTokens && !card.IsToken) return false;
            }
        error = null;
        return true;
    }
}
