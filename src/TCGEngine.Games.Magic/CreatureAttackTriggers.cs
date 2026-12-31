// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a creature you control attacks, it gets +1/+1 until end of turn." / "Whenever a Dragon you control attacks, ..." /
/// "Whenever another creature you control attacks, ...": one trigger per attacking creature that matches the printed subject
/// (CR 508.1m, 603.2), collected for each attacker on its own with that creature as the event's object ("it", "that creature").
/// Also "Whenever a creature attacks you, ..." (Briar Patch / Hissing Miasma): triggers when an opponent creature attacks this
/// permanent's controller.
/// </summary>
internal static partial class CreatureAttackTriggers
{
    [GeneratedRegex(@"\AWhenever (?<another>another |an? )(?<subject>[^,]+? you control(?: [^,]*)?) attacks, ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    [GeneratedRegex(@"\AWhenever (?<subject>a creature|an? [^,]+?) attacks you, ", RegexOptions.CultureInvariant)]
    private static partial Regex AttacksYouHead();

    /// <summary>"Whenever a goaded creature attacks, it deals 1 damage to its controller." (Vengeful Ancestor): any player's goaded attacker.</summary>
    internal const string GoadedAttackerLine = "Whenever a goaded creature attacks, it deals 1 damage to its controller.";

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (text.Trim() == GoadedAttackerLine)
            return new TriggeredAbility(id, "Whenever a goaded creature attacks", TriggerType.OnAttacks, [], [], [new EventObjectDamagesItsControllerEffect(1)], text,
                [new CreatureAttacksCondition("goaded creature", false, anyController: true)], needsOnBattlefield: true, step: "");
        var head = Head().Match(text);
        if (head.Success && PermanentSubject.Read(head.Groups["subject"].Value) is not null
            && PermanentSubject.IsCreatureSubject(head.Groups["subject"].Value))
        {
            var body = text[head.Length..];
            var namesAttacker = Regex.IsMatch(body, @"\b(?:it|its|it's|that creature)\b", RegexOptions.IgnoreCase);
            var effects = AttacksAloneTriggers.ObjectBody(body) ?? (!namesAttacker && ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } exact
                && !exact.Any(effect => ExactTriggerBody.IsQuestion(effect) && effect is not OptionalTriggerEffect) ? exact : null);
            return effects is null ? null
                : new TriggeredAbility(id, head.Value.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], effects, text,
                    [new CreatureAttacksCondition(head.Groups["subject"].Value, head.Groups["another"].Value == "another ")],
                    needsOnBattlefield: true, step: "");
        }

        var you = AttacksYouHead().Match(text);
        if (!you.Success) return null;
        var subject = you.Groups["subject"].Value;
        var normalized = subject.StartsWith("a ", StringComparison.OrdinalIgnoreCase) ? subject[2..] : subject.StartsWith("an ", StringComparison.OrdinalIgnoreCase) ? subject[3..] : subject;
        if (!PermanentSubject.IsCreatureSubject(normalized) && !PermanentSubject.IsCreatureSubject(subject)) return null;
        var bodyYou = text[you.Length..];
        var namesAttackerYou = Regex.IsMatch(bodyYou, @"\b(?:it|its|it's|that creature)\b", RegexOptions.IgnoreCase);
        var effectsYou = AttacksAloneTriggers.ObjectBody(bodyYou) ?? (!namesAttackerYou && ExactTriggerBody.Read(bodyYou, card.Name) is { Count: > 0 } exactYou
            && !exactYou.Any(effect => ExactTriggerBody.IsQuestion(effect) && effect is not OptionalTriggerEffect) ? exactYou : null);
        return effectsYou is null ? null
            : new TriggeredAbility(id, you.Value.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], effectsYou, text,
                [new CreatureAttacksCondition(subject, false, attacksYou: true)],
                needsOnBattlefield: true, step: "");
    }

    [GeneratedRegex(@"\AWhenever an opponent attacks you and/or one or more planeswalkers you control, ", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentAttacksHead();

    /// <summary>
    /// "Whenever an opponent attacks you and/or one or more planeswalkers you control, &lt;body about that player&gt;." (Cunning
    /// Rhetoric): once per declaration of attackers in which an opponent's creatures attack this controller or their
    /// planeswalkers (CR 508.1, 603.2); "that player" is the attacking player (MagicRules' attack declaration records it).
    /// </summary>
    internal static TriggeredAbility? ReadOpponentAttacks(XmageCard card, string text, string id)
    {
        if (OpponentAttacksHead().Match(text) is not { Success: true } head) return null;
        var body = text[head.Length..];
        if (Regex.IsMatch(body, @"\b(?:that creature|those creatures|they|them|their)\b", RegexOptions.IgnoreCase)) return null;
        if (ExactTriggerBody.Read(body, card.Name) is not { Count: > 0 } effects
            || effects.Any(effect => ExactTriggerBody.IsQuestion(effect) && effect is not OptionalTriggerEffect)
            // "it" is read only inside the impulse grant ("for as long as it remains exiled", "to cast it").
            || Regex.IsMatch(body, @"\b(?:it|It)\b") && !effects.Any(effect => effect is EventPlayerImpulseEffect)) return null;
        return new TriggeredAbility(id, head.Value.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], effects, text,
            [new OpponentAttacksYouCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool SupportsOpponentAttacks(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [OpponentAttacksYouCondition] }
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && ReadOpponentAttacks(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is { } again
        && again.Effects.Count == ability.Effects.Count && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);

    internal static bool IsPerAttacker(TriggeredAbility ability) =>
        ability.Conditions is [CreatureAttacksCondition] or [LevelBandCondition, CreatureAttacksCondition]
        // "Whenever a creature you control with a +1/+1 counter on it attacks" (CounterAttackTriggers): one trigger per such creature
        // (CR 603.2), and that creature is the event object, so "defending player" is the player it attacks (CR 802.2a).
        || ability.Conditions is [CounteredAttackerCondition];

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [CreatureAttacksCondition carried] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is { Conditions: [CreatureAttacksCondition expected] } again
        && expected.Subject == carried.Subject && expected.Another == carried.Another && expected.AttacksYou == carried.AttacksYou
        && expected.AnyController == carried.AnyController
        && again.Effects.Count == ability.Effects.Count && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id)
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}

/// <summary>The one attacking creature of this event is controlled by this trigger's controller and matches the subject.</summary>
internal sealed class CreatureAttacksCondition(string subject, bool another, bool attacksYou = false, bool anyController = false) : IEventAwareCondition, IEventPlayerCondition
{
    internal string Subject { get; } = subject;
    /// <summary>The attacker may be any player's creature ("a goaded creature").</summary>
    internal bool AnyController { get; } = anyController;
    internal bool Another { get; } = another;
    internal bool AttacksYou { get; } = attacksYou;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => AttacksYou ? "a creature attacked you" : $"a {Subject} attacked";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers)
    {
        if (attackers is not [var attacker]) return false;
        if (context.State.Cards.TryGet(attacker) is not { } card) return false;
        if (AttacksYou)
        {
            if (card.Controller == context.Controller) return false;
            if (context.State.PhaseContext is not MagicCombatContext combat) return false;
            return MagicRules.AttackTargetOf(combat, attacker).Player == context.Controller;
        }
        if (AnyController) return Subject == "goaded creature" && Goad.RequiresAttack(context.State, card);
        return card.Controller == context.Controller
            && (!Another || attacker != context.Resolution.Source)
            && PermanentSubject.Read(Subject) is { } test && test(context.State, card, context.Controller);
    }
}

/// <summary>Some declared attacker is an opponent's creature attacking this trigger's controller or a planeswalker that player
/// controls (not a battle).</summary>
internal sealed class OpponentAttacksYouCondition : IEventAwareCondition, IEventPlayerCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "an opponent attacked you and/or one or more planeswalkers you control";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        context.State.PhaseContext is MagicCombatContext combat
        && attackers.Any(attacker => context.State.Cards.TryGet(attacker) is { } card
            && context.State.OpponentsOf(context.Controller).Any(opponent => opponent.Id == card.Controller)
            && MagicRules.AttackTargetOf(combat, attacker) is var aimed && aimed.Player == context.Controller
            && (aimed.Planeswalker is not { } walker || context.State.Cards.TryGet(walker) is { } attacked
                && attacked.Controller == context.Controller
                && context.State.Cards.GetDefinition(walker).Types.Contains(MagicCardTypes.Planeswalker)));
}
