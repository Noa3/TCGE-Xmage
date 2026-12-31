// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a creature you control attacks, if it enlisted a creature this combat, the
/// creature that attacked gains double strike until end of turn. If that creature's power
/// is 4 or greater, draw a card." (Aradesh, the Founder): a per-attacker watcher trigger
/// (collected with the attacker as its event object, like Jandor's), gated on the enlisted
/// mark Enlist stamps at declaration.
/// </summary>
internal static partial class EnlistedAttackTriggers
{
    [GeneratedRegex(@"\AWhenever a creature you control attacks, if it enlisted a creature this combat, ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    // The payoff EnlistedAttackPayoffEffect carries out; any other body is a different card.
    private const string Body = "the creature that attacked gains double strike until end of turn. If that creature's power is 4 or greater, draw a card.";

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Head().Match(text) is not { Success: true } head || text[head.Length..].Trim() != Body) return null;
        return new TriggeredAbility(id, head.Value.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [],
            [new EnlistedAttackPayoffEffect()], text, [new EnlistedAttackerCondition()],
            needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [EnlistedAttackerCondition], Effects: [EnlistedAttackPayoffEffect] }
        && Head().Match(ability.Text) is { Success: true } head && ability.Text[head.Length..].Trim() == Body
        && definition.OracleText.Split('$').Any(field => AbilityWords.Strip(field.Trim()) == ability.Text);
}

/// <summary>The attacking creature enlisted another creature this combat (its Enlist mark holds).</summary>
internal sealed class EnlistedAttackerCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "it enlisted a creature this combat";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Any(id => context.State.Cards.TryGet(id) is { } card && card.Controller == context.Controller
            && Enlist.Enlisted(context.State, id));
}

/// <summary>
/// "Whenever Benalish Knight-Counselor enlists a creature, you get a one-time boon with
/// 'When you cast a creature spell, that creature enters with a +1/+1 counter on it.'":
/// the same per-attacker collection as Aradesh's watcher, gated on the source itself
/// having enlisted; the payoff banks a boon on the controller's resources.
/// </summary>
internal static partial class EnlistedBoonTriggers
{
    // The boon EnlistBoonEffect banks; any other body is a different card.
    private const string Boon = "you get a one-time boon with \"When you cast a creature spell, that creature enters with a +1/+1 counter on it.\"";

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        foreach (var head in HeadsFor(card.Name))
        {
            if (!text.StartsWith(head, StringComparison.Ordinal) || text[head.Length..].Trim() != Boon) continue;
            return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [],
                [new EnlistBoonEffect()], text, [new EnlistedSelfCondition()],
                needsOnBattlefield: true, step: "");
        }
        return null;
    }

    private static IEnumerable<string> HeadsFor(string name)
    {
        yield return $"Whenever {name} enlists a creature, ";
        if (name.Contains(',')) yield return $"Whenever {name[..name.IndexOf(',')]} enlists a creature, ";
        yield return "Whenever this creature enlists a creature, ";
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [EnlistedSelfCondition], Effects: [EnlistBoonEffect] }
        && HeadsFor(definition.Name).Any(head => ability.Text.StartsWith(head, StringComparison.Ordinal) && ability.Text[head.Length..].Trim() == Boon)
        && definition.OracleText.Split('$').Any(field => AbilityWords.Strip(field.Trim()) == ability.Text);
}

/// <summary>The trigger's own source is among the attackers and enlisted a creature this combat.</summary>
internal sealed class EnlistedSelfCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "it enlists a creature";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Contains(context.Resolution.Source) && Enlist.Enlisted(context.State, context.Resolution.Source);
}

/// <summary>Aradesh's payoff on the enlisted attacker: double strike until end of turn, and
/// a draw when its power (counter included) is at least 4.</summary>
internal sealed class EnlistedAttackPayoffEffect : EffectComponent
{
    public override string Id => "magic:enlisted-attack-payoff";
    public override string Describe() =>
        "the creature that attacked gains double strike until end of turn; if its power is 4 or greater, draw a card";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController?.Object is not { } attackerId || !attackerId.IsValid
            || context.State.Cards.TryGet(attackerId) is not { Zone.Kind: ZoneKind.Battlefield } attacker) return;
        GrantKeywordUntilEndOfTurnEffect.TryGrant(attacker, MagicKeywords.DoubleStrike, context.State.TurnNumber);
        context.Log(FormattableString.Invariant(
            $"{MagicCardNames.Name(context, attacker)} gains double strike until end of turn."));
        if (MagicRules.PowerOf(context.State, attacker) >= 4)
        {
            context.Runtime.DrawCard(context.Controller, 1);
            context.Log(FormattableString.Invariant($"{context.Controller} draws a card."));
        }
    }
}

/// <summary>Benalish Knight-Counselor's one-time boon: banked on the controller's resources
/// when it enlists, spent by the next creature spell that controller casts (the entering
/// creature gets the counter at BattlefieldEntryCounters, like a kicked entry).</summary>
internal sealed class EnlistBoonEffect : EffectComponent
{
    public override string Id => "magic:enlist-boon-grant";
    public override string Describe() =>
        "you get a one-time boon with \"When you cast a creature spell, that creature enters with a +1/+1 counter on it.\"";

    public override void Resolve(EffectContext context)
    {
        context.State.Player(context.Controller).Resources.Add(EnlistBoon.ResourceKey, 1);
        context.Log(FormattableString.Invariant($"{context.Controller} gets a one-time boon."));
    }
}

internal static class EnlistBoon
{
    internal const string ResourceKey = "magic.enlist-boon";
    internal const string SpentTag = "magic.enlist-boon-spent";

    /// <summary>At cast completion: a banked boon stamps the creature spell's card so its
    /// entry carries the counter (face-down casts spend nothing, like printed entry counters).</summary>
    internal static void ConsumeOnCast(MatchState state, PlayerId payer, CardInstanceId card, CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Creature)) return;
        if (state.Cards.TryGet(card) is not { IsFaceDown: false } castCard) return;
        var boons = state.Player(payer).Resources;
        if (boons[ResourceKey] <= 0) return;
        boons.Add(ResourceKey, -1);
        castCard.Tags.Add(SpentTag);
    }
}
