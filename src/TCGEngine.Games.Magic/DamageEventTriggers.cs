// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever ~ / enchanted creature / equipped creature deals [combat] damage, ..." and "Whenever ~ / enchanted creature is
/// dealt [combat] damage, ..." with exact bodies, which may use the damage amount ("you gain that much life"). Damage to a
/// permanent is recorded on that permanent (a TurnBound entry "source:amount:combat", snapshotted with it) and dispatched by
/// MagicRules before the next state-based check; damage to a player is dispatched at once.
/// </summary>
internal static class DamageEventTriggers
{
    internal const string Marker = "magic.damage-event";

    private static IEnumerable<(string Head, bool Combat, bool Attached, bool IsDealt)> Heads(string name) =>
        new[] { name, "this creature" }.SelectMany(subject => new (string, bool, bool, bool)[]
        {
            ($"Whenever {subject} deals damage, ", false, false, false),
            ($"Whenever {subject} deals combat damage, ", true, false, false),
            ($"Whenever {subject} is dealt damage, ", false, false, true),
            ($"Whenever {subject} is dealt combat damage, ", true, false, true),
        }).Concat(new[] { "enchanted", "equipped" }.SelectMany(kind => new (string, bool, bool, bool)[]
        {
            ($"Whenever {kind} creature deals damage, ", false, true, false),
            ($"Whenever {kind} creature deals combat damage, ", true, true, false),
            ($"Whenever {kind} creature is dealt damage, ", false, true, true),
            // The "When enchanted creature is dealt damage" printings (Frozen Solid cycle).
            ($"When {kind} creature deals damage, ", false, true, false),
            ($"When {kind} creature deals combat damage, ", true, true, false),
            ($"When {kind} creature is dealt damage, ", false, true, true),
        }));

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        foreach (var (head, combat, attached, isDealt) in Heads(card.Name))
        {
            if (!text.StartsWith(head, StringComparison.Ordinal)) continue;
            // "Whenever enchanted creature is dealt damage, destroy it." (Frozen Solid,
            // Mire Blight, Mortal Wound): the event object is the enchanted creature.
            if (attached && isDealt && text[head.Length..].Trim() == "destroy it.")
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnIsDealtDamage,
                    [], [], [new DestroyAttachedHostEffect()], text,
                    [new DamageEventCondition(combat, attached)], needsOnBattlefield: true, step: "");
            if (body(text[head.Length..]) is { } effects)
            {
                var trigger = isDealt ? TriggerType.OnIsDealtDamage : TriggerType.OnDealsDamage;
                // A player-targeted body ("target opponent loses that much life", Barbed
                // Servitor) expands here: the target is chosen as the trigger is put on the stack.
                if (effects is [TargetedBody targeted] && targeted.Spec is PlayerTargetSpec or DamageTargetSpec)
                    return new TriggeredAbility(id, head.TrimEnd(' ', ','), trigger,
                        [], [targeted.Spec], targeted.Effects, text, [new DamageEventCondition(combat, attached)], needsOnBattlefield: true, step: "");
                if (effects is not [TargetedBody])
                    return new TriggeredAbility(id, head.TrimEnd(' ', ','), trigger,
                        [], [], effects, text, [new DamageEventCondition(combat, attached)], needsOnBattlefield: true, step: "");
            }
        }
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDealsDamage or TriggerType.OnIsDealtDamage, Costs.Count: 0,
            NeedsOnBattlefield: true, Step.Length: 0, Conditions: [DamageEventCondition condition] }
        && Heads(definition.Name).FirstOrDefault(entry => ability.Text.StartsWith(entry.Head, StringComparison.Ordinal)) is { Head: { } head } match
        && match.Combat == condition.Combat && match.Attached == condition.Attached
        && match.IsDealt == (ability.Trigger == TriggerType.OnIsDealtDamage)
        && (ability.Targets.Count > 0
            ? SupportsTargeted(definition, ability)
            : match.Attached && match.IsDealt && ability.Text[head.Length..].Trim() == "destroy it."
                ? ability.Effects is [DestroyAttachedHostEffect]
                : ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects))
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);

    private static bool SupportsTargeted(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability.Targets is not [PlayerTargetSpec or DamageTargetSpec]) return false;
        var probe = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        return Read(probe, ability.Text, ability.Id, body =>
                ExactTriggerBody.Read(body, definition.Name) is { Count: > 0 } exact && !ExactTriggerBody.HasUnanswerableScry(exact) ? exact
                : TargetedTriggerBody.Read(body, definition.Name, another: true) is { } targeted ? [targeted] : null)
            is { } again
            && again.Trigger == ability.Trigger && again.NeedsOnBattlefield == ability.NeedsOnBattlefield && again.Step == ability.Step
            && again.Targets.Count == ability.Targets.Count
            && again.Targets.Zip(ability.Targets).All(pair => pair.First.Describe() == pair.Second.Describe())
            && again.Effects.Count == ability.Effects.Count
            && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
    }

    /// <summary>Whether any permanent has a damage-event trigger (a cheap guard before recording).</summary>
    internal static bool Matters(MatchState state) => state.Battlefields.Any(card => !card.IsFaceDown
        && ((state.Cards.GetDefinition(card.Id).OracleText is var text
                && (text.Contains(" damage to a creature, ", StringComparison.Ordinal) || text.Contains(" damage, ", StringComparison.Ordinal)
                    && (text.Contains(" deals damage, ", StringComparison.Ordinal)
                    || text.Contains(" deals combat damage, ", StringComparison.Ordinal) || text.Contains(" is dealt damage, ", StringComparison.Ordinal)
                    || text.Contains(" is dealt combat damage, ", StringComparison.Ordinal))))
            || card.TurnBound.Any(effect => effect.Kind.StartsWith(GrantedAbilities.TurnGrantPrefix, StringComparison.Ordinal)
                && (effect.ExpiresOnTurn is null || effect.ExpiresOnTurn >= state.TurnNumber)
                && effect.Keyword is { } clause
                && (clause.Contains(" deals damage, ", StringComparison.Ordinal)
                    || clause.Contains(" deals combat damage, ", StringComparison.Ordinal)
                    || clause.Contains(" is dealt damage, ", StringComparison.Ordinal)
                    || clause.Contains(" is dealt combat damage, ", StringComparison.Ordinal)))));

    /// <summary>Remember that <paramref name="source"/> dealt damage to the permanent <paramref name="target"/>.</summary>
    internal static void Record(MatchState state, CardInstanceId source, CardInstanceId target, int dealt, bool combat)
    {
        if (dealt <= 0 || state.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Battlefield } permanent || !Matters(state)) return;
        permanent.TurnBound.Add(new TurnBoundEffect(Marker,
            string.Create(CultureInfo.InvariantCulture, $"{source.Value}:{dealt}:{(combat ? 1 : 0)}"), state.TurnNumber + 1));
    }

    internal static (CardInstanceId Source, int Amount, bool Combat)? Parse(string? key)
    {
        var parts = key?.Split(':');
        return parts is [var source, var amount, var combat]
            && long.TryParse(source, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && int.TryParse(amount, NumberStyles.None, CultureInfo.InvariantCulture, out var dealt) && dealt > 0
            && combat is "0" or "1"
            ? (new CardInstanceId(id), dealt, combat == "1") : null;
    }
}

/// <summary>The damage event names the trigger's own permanent, or the creature it is attached to.</summary>
internal sealed class DamageEventCondition(bool combat, bool attached) : IEventAwareCondition
{
    internal bool Combat { get; } = combat;
    internal bool Attached { get; } = attached;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => Attached ? "the creature it is attached to was involved in the damage" : "this permanent was involved in the damage";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var creature]
        && (Attached
            ? context.State.Cards.TryGet(context.Resolution.Source) is { } attachment && attachment.AttachedTo == creature
            : creature == context.Resolution.Source);
}

/// <summary>
/// "Whenever ~ deals [combat] damage to a creature, &lt;body&gt;" (Kashi-Tribe Reaver, Sosuke's Warriors): dispatched with the damaged
/// creature as the event's object, which "that creature" names: destroy it [now or at end of combat], tap it [and it doesn't untap
/// during its controller's next untap step]. Other exact bodies may not name it.
/// </summary>
internal static partial class CreatureDamageTriggers
{
    private static IEnumerable<(string Head, bool Combat)> Heads(string name) =>
        new[] { name, "this creature" }.Concat(name.Contains(',') ? [name[..name.IndexOf(',')]] : [])
            .SelectMany(subject => new[] { ($"Whenever {subject} deals combat damage to a creature, ", true), ($"Whenever {subject} deals damage to a creature, ", false) });

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?:(?<destroy>destroy that creature)(?<eoc> at end of combat)?(?<noregen>\. (?:It|The creature|That creature) can't be regenerated)?|(?<tap>tap that creature)(?<skip>(?: and it|\. (?:It|That creature)) doesn't untap during its controller's next untap step)?)\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex ObjectBody();

    private static IReadOnlyList<IEffect>? Body(XmageCard card, string body)
    {
        var text = ExactActivationBody.WithoutReminder(body.Trim());
        if (ObjectBody().Match(text) is { Success: true } match)
            return [new EventObjectActionEffect(match.Groups["destroy"].Success
                ? match.Groups["eoc"].Success ? "destroy-end-of-combat" : match.Groups["noregen"].Success ? "destroy-noregen" : "destroy"
                : match.Groups["skip"].Success ? "tap-skip-untap" : "tap")];
        if (System.Text.RegularExpressions.Regex.IsMatch(text, @"\b(?:that creature|it|its)\b")) return null;
        return ExactTriggerBody.Read(text, card.Name) is { Count: > 0 } exact && !exact.Any(ExactTriggerBody.IsQuestion) ? exact : null;
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        foreach (var (head, combat) in Heads(card.Name))
            if (text.StartsWith(head, StringComparison.Ordinal) && Body(card, text[head.Length..]) is { } effects)
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnDealsDamage, [], [], effects, text,
                    [new CreatureDamageCondition(combat)], needsOnBattlefield: true, step: "");
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnDealsDamage, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
                Conditions: [CreatureDamageCondition condition] }) return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        return Read(card, ability.Text, ability.Id) is { } again && again.Conditions is [CreatureDamageCondition same] && same.Combat == condition.Combat
            && again.Effects.Count == ability.Effects.Count && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
    }
}

/// <summary>The source dealt (combat) damage to a creature, the event's object.</summary>
internal sealed class CreatureDamageCondition(bool combat) : IEventAwareCondition
{
    internal bool Combat { get; } = combat;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => Combat ? "this creature dealt combat damage to a creature" : "this creature dealt damage to a creature";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var source] && source == context.Resolution.Source;
}

/// <summary>Acts on the event's creature ("that creature"): destroy it now or at end of combat, or tap it (and skip its next untap).</summary>
internal sealed class EventObjectActionEffect(string action) : EffectComponent
{
    internal string Action { get; } = action;
    public override string Id => "event-object:" + Action;
    public override string Describe() => Action switch
    {
        "destroy" => "destroy that creature",
        "destroy-noregen" => "destroy that creature; it can't be regenerated",
        "destroy-end-of-combat" => "destroy that creature at end of combat",
        "tap" => "tap that creature",
        _ => "tap that creature; it doesn't untap during its controller's next untap step",
    };

    public override void Resolve(EffectContext ctx)
    {
        // CR 603.7: the delayed ability is created also when that creature has already left - it then triggers and does nothing.
        if (Action == "destroy-end-of-combat")
        {
            EndOfCombatDelayed.Schedule(ctx, EndOfCombatDelayed.DestroyThatCreature,
                ctx.Resolution.EventController is { Object: var damaged } && ctx.State.Cards.TryGet(damaged) is { } creature ? [creature] : []);
            return;
        }
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        switch (Action)
        {
            case "destroy": ctx.Runtime.DestroyPermanent(id, "destroy that creature"); break;
            case "destroy-noregen": ctx.Runtime.DestroyPermanent(id, "destroy that creature", allowRegeneration: false); break;
            default:
                ctx.Runtime.Tap(id);
                if (Action == "tap-skip-untap")
                {
                    var mark = new TurnBoundEffect(SkipTargetsNextUntapEffect.Kind, null, null);
                    if (!card.TurnBound.Contains(mark)) card.TurnBound.Add(mark);
                }
                break;
        }
    }
}
