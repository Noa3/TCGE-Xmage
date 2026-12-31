// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever Odric, Master Tactician and at least three other creatures attack, you choose
/// which creatures block this combat and how those creatures block." (Odric, Master
/// Tactician): the trigger resolves before blockers are declared and stamps the combat so
/// the attacking player declares the blocks (ordinary blocking legality still applies,
/// judged for the defending player's creatures). Split attacks keep APNAP declarations.
/// </summary>
internal static class OdricTriggers
{
    internal static IEnumerable<string> Heads(string name) =>
        new[] { name, "this creature" }.Select(subject => $"Whenever {subject} and at least three other creatures attack, ");

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        foreach (var head in Heads(card.Name))
        {
            if (!text.StartsWith(head, StringComparison.Ordinal)) continue;
            var body = text[head.Length..];
            if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], effects, text,
                    [new OdricAttackCondition()], needsOnBattlefield: true, step: "");
            if (TargetedTriggerBody.Read(body, card.Name, another: false) is { } targeted)
                return TargetedTriggerBody.Expand(new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], [targeted],
                    text, [new OdricAttackCondition()], needsOnBattlefield: true, step: ""));
        }
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [OdricAttackCondition] }
        && Heads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } head
        && (ability.Targets.Count == 0
            ? ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            : TargetedTriggerBody.Supports(definition, ability));
}

/// <summary>This creature was declared as an attacker with at least three other creatures (CR 508.1m).</summary>
internal sealed class OdricAttackCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this creature and at least three other creatures attacked";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Contains(context.Resolution.Source) && attackers.Distinct().Count() >= 4
        && attackers.All(id => context.State.Cards.TryGet(id) is { } card && card.Controller == context.Controller);
}

/// <summary>"you choose which creatures block this combat and how those creatures block":
/// the attacking player declares this combat's blocks instead of the defending player.</summary>
internal sealed class OdricChooseBlockersEffect : EffectComponent
{
    public override string Id => "odric:choose-blockers";
    public override string Describe() => "you choose which creatures block this combat and how those creatures block";

    public override void Resolve(EffectContext context)
    {
        if (context.State.PhaseContext is MagicCombatContext combat)
        {
            combat.AttackerChoosesBlockers = true;
            context.Log($"{context.Controller} chooses which creatures block this combat.");
        }
    }
}

public sealed partial class MagicCombatContext
{
    /// <summary>Odric, Master Tactician: the attacking player declares this combat's blocks.</summary>
    public bool AttackerChoosesBlockers { get; set; }
}
