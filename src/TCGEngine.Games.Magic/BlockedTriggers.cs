// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever ~ becomes blocked, ...", "Whenever ~ blocks or becomes blocked, ...", Bushido N and Rampage N (CR 509.3c,
/// 702.45, 702.23). MagicRules collects them once after blockers are declared, with the attackers that became blocked and
/// the blockers as the event's subjects.
/// </summary>
internal static partial class BlockedTriggers
{
    [GeneratedRegex(@"\A(?<kind>Bushido|Rampage) (?<n>[1-9])(?: \(.*\))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Keyword();

    // CR 702.25a: "Whenever a creature without flanking blocks this creature, the blocking creature gets -1/-1 until end of turn."
    [GeneratedRegex(@"\AFlanking(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex FlankingLine();

    [GeneratedRegex(@"\A(?:Whenever|When) (?<subject>.+?) (?<verb>blocks or becomes blocked|becomes blocked|blocks)(?: by (?<qualifier>[^,]+))?, (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlockedHead();

    [GeneratedRegex(@"\Ait gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn and you gain (?<gain>\d+) life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostPumpAndGainLife();

    [GeneratedRegex(@"\Ait gets (?<p>[+-]\d+)/(?<t>[+-]\d+) and gains? (?<kw>[a-z ,]+?) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostPumpAndKeyword();

    [GeneratedRegex(@"\Ait gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostPump();

    [GeneratedRegex(@"\Ait gains? (?<kw>[a-z ,]+?) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostKeyword();

    [GeneratedRegex(@"\A(?<who>.+) deals (?<n>\d+) damage to each creature blocking it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlockersDamageBody();

    [GeneratedRegex(@"\Aeach creature blocking it gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlockersPumpBody();

    [GeneratedRegex(@"\Ait deals (?<n>\d+) damage to defending player\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostDefendingPlayerDamageBody();

    [GeneratedRegex(@"\A(?<may>you may )?put (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) \+1/\+1 counters? on it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostCounterBody();

    private static bool IsHostControllerClause(string body) =>
        Regex.IsMatch(body, @"\A(?:its|that land's) controller\b", RegexOptions.CultureInvariant);

    private static bool IsNamedSelf(string who, string name) =>
        who == name || (name.Contains(',') && who == name[..name.IndexOf(',')]) || who is "it" or "this creature";

    private static IReadOnlyList<IEffect>? BlockerEffect(string name, string body)
    {
        var text = body.Trim();
        if (BlockersDamageBody().Match(text) is { Success: true } damage && IsNamedSelf(damage.Groups["who"].Value, name)
            && int.TryParse(damage.Groups["n"].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var amount) && amount is > 0 and < 100)
            return [new BlockersEffect(BlockersEffectKind.Damage, amount)];
        if (BlockersPumpBody().Match(text) is { Success: true } pump
            && int.TryParse(pump.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var power)
            && int.TryParse(pump.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var toughness))
            return [new BlockersEffect(BlockersEffectKind.Pump, power, toughness)];
        return null;
    }

    private static IReadOnlyList<IEffect>? AttachedBody(string body)
    {
        var text = body.Trim();
        if (text == "destroy it.") return [new AttachedHostEffect(HostAction.Destroy)];
        if (HostCounterBody().Match(text) is { Success: true } counter
            && AttachedAttackTriggers.HostCounterCount(counter) is > 0 and < 100 and var count)
        {
            var effect = new CounterOnAttachedHostEffect(count);
            return [counter.Groups["may"].Success ? new OptionalTriggerEffect([effect]) : effect];
        }
        if (HostDefendingPlayerDamageBody().Match(text) is { Success: true } defenderDamage
            && int.TryParse(defenderDamage.Groups["n"].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var defenderAmount) && defenderAmount is > 0 and < 100)
            return [new AttachedHostEffect(HostAction.DamageDefendingPlayer, defenderAmount)];
        if (HostPumpAndGainLife().Match(text) is { Success: true } both
            && int.TryParse(both.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var power)
            && int.TryParse(both.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var toughness)
            && int.TryParse(both.Groups["gain"].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var life))
            return [new AttachedHostEffect(HostAction.Pump, power, toughness), new ChangeLifeEffect(life)];
        if (HostPumpAndKeyword().Match(text) is { Success: true } keywordPump
            && int.TryParse(keywordPump.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var power2)
            && int.TryParse(keywordPump.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var toughness2)
            && KeywordGrants.Parse(keywordPump.Groups["kw"].Value) is { Count: > 0 } keywords
            && keywords.All(SourceSelfBody.IsGrantable))
            return [new AttachedHostEffect(HostAction.Pump, power2, toughness2), .. keywords.Select(word => new AttachedHostEffect(HostAction.Keyword, keyword: word))];
        if (HostPump().Match(text) is { Success: true } pumpOnly
            && int.TryParse(pumpOnly.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var power3)
            && int.TryParse(pumpOnly.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var toughness3))
            return [new AttachedHostEffect(HostAction.Pump, power3, toughness3)];
        if (HostKeyword().Match(text) is { Success: true } keywordOnly
            && KeywordGrants.Parse(keywordOnly.Groups["kw"].Value) is { Count: > 0 } only
            && only.All(SourceSelfBody.IsGrantable))
            return only.Select(word => new AttachedHostEffect(HostAction.Keyword, keyword: word)).ToArray();
        return null;
    }

    private static bool TryParseHead(string name, IReadOnlyList<string> types, string text, out bool blocksOnly,
        out bool orBlocks, out bool attached, out string? partner, out string body)
    {
        blocksOnly = false; orBlocks = false; attached = false; partner = null; body = string.Empty;
        if (BlockedHead().Match(text) is not { Success: true } match) return false;
        if (!CombatPartnerTriggers.TrySubject(match.Groups["subject"].Value, name, types, out attached)) return false;
        if (!CombatPartnerTriggers.TryNormalizePartner(match.Groups["qualifier"].Success ? match.Groups["qualifier"].Value : null, out partner))
            return false;
        var verb = match.Groups["verb"].Value;
        blocksOnly = verb == "blocks";
        orBlocks = verb == "blocks or becomes blocked";
        body = match.Groups["body"].Value;
        return true;
    }

    private static bool HasHostPronoun(string body) =>
        Regex.IsMatch(body, @"\b(?:it|its|itself)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        if (FlankingLine().IsMatch(text.Trim()))
            return new TriggeredAbility(id, "Flanking", TriggerType.OnBecomesBlocked, [], [], [new FlankingEffect()], text.Trim(),
                [new SelfBecameBlockedCondition(false)], needsOnBattlefield: true, step: "");
        if (Keyword().Match(text) is { Success: true } keyword)
        {
            var n = keyword.Groups["n"].Value[0] - '0';
            IReadOnlyList<IEffect>? effects = keyword.Groups["kind"].Value == "Rampage"
                ? [new RampageEffect(n)] : body($"it gets +{n}/+{n} until end of turn.");
            return effects is null ? null : new TriggeredAbility(id, keyword.Groups["kind"].Value + " " + n, TriggerType.OnBecomesBlocked,
                [], [], effects, text, [new SelfBecameBlockedCondition(keyword.Groups["kind"].Value == "Bushido")],
                needsOnBattlefield: true, step: "");
        }
        if (!TryParseHead(card.Name, card.Types, text, out var blocksOnly, out var orBlocks, out var attached, out var partner, out var remainder))
            return null;
        IReadOnlyList<IEffect>? blockedEffects;
        if (!blocksOnly && BlockerEffect(card.Name, remainder) is { } blockerEffect)
            blockedEffects = blockerEffect;
        else if (attached && HasHostPronoun(remainder))
            blockedEffects = AttachedBody(remainder) ?? (IsHostControllerClause(remainder) ? body(remainder) : null);
        else
            blockedEffects = body(remainder);
        if (blockedEffects is null) return null;
        if (blocksOnly)
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnBlocks, [], [], blockedEffects, text,
                [new SelfBlockCondition(partner, attached)], needsOnBattlefield: true, step: "");
        return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnBecomesBlocked, [], [], blockedEffects, text,
            [new SelfBecameBlockedCondition(orBlocks, partner, attached)], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }) return false;
        if (ability is { Trigger: TriggerType.OnBlocks, Conditions: [SelfBlockCondition blocksCondition] })
            return TryParseHead(definition.Name, definition.Types, ability.Text, out var blocksOnly, out _, out var blockAttached,
                    out var blockPartner, out var blockBody)
                && blocksOnly && blockAttached == blocksCondition.Attached && blockPartner == blocksCondition.Partner
                && (blockAttached && HasHostPronoun(blockBody)
                    ? AttachedBody(blockBody) is { } blockHostEffects
                        ? SameEffects(blockHostEffects, ability.Effects)
                        : IsHostControllerClause(blockBody) && ExactTriggerBody.Matches(blockBody, definition.Name, ability.Effects)
                    : ExactTriggerBody.Matches(blockBody, definition.Name, ability.Effects));
        if (ability is not { Trigger: TriggerType.OnBecomesBlocked, Conditions: [SelfBecameBlockedCondition condition] }) return false;
        if (FlankingLine().IsMatch(ability.Text))
            return !condition.OrBlocks && condition.Partner is null && !condition.Attached && ability.Effects is [FlankingEffect];
        if (Keyword().Match(ability.Text) is { Success: true } keyword)
        {
            var n = keyword.Groups["n"].Value[0] - '0';
            return condition.Partner is null && !condition.Attached && (keyword.Groups["kind"].Value == "Rampage"
                ? !condition.OrBlocks && ability.Effects is [RampageEffect { Amount: var amount }] && amount == n
                : condition.OrBlocks && ExactTriggerBody.Matches($"it gets +{n}/+{n} until end of turn.", definition.Name, ability.Effects));
        }
        if (!TryParseHead(definition.Name, definition.Types, ability.Text, out var blocksOnly2, out var orBlocks, out var attached,
                out var partner, out var body) || blocksOnly2) return false;
        return orBlocks == condition.OrBlocks && attached == condition.Attached && partner == condition.Partner
            && (BlockerEffect(definition.Name, body) is { } blockerEffects
                ? SameEffects(blockerEffects, ability.Effects)
                : attached && HasHostPronoun(body)
                    ? AttachedBody(body) is { } bodyHostEffects
                        ? SameEffects(bodyHostEffects, ability.Effects)
                        : IsHostControllerClause(body) && ExactTriggerBody.Matches(body, definition.Name, ability.Effects)
                    : ExactTriggerBody.Matches(body, definition.Name, ability.Effects));
    }

    private static bool SameEffects(IReadOnlyList<IEffect> expected, IReadOnlyList<IEffect> actual) =>
        expected.Count == actual.Count && expected.Zip(actual).All(pair => pair.First.Id == pair.Second.Id);
}

/// <summary>The source is an attacker that became blocked, or (for "blocks or becomes blocked") one of the new blockers.</summary>
internal sealed class SelfBecameBlockedCondition : IEventAwareCondition
{
    internal SelfBecameBlockedCondition(bool orBlocks, string? partner = null, bool attached = false)
    {
        OrBlocks = orBlocks;
        Partner = partner;
        Attached = attached;
    }

    internal bool OrBlocks { get; }
    /// <summary>Normalized description of the blocking/blocked counterpart, or null for any.</summary>
    internal string? Partner { get; }
    internal bool Attached { get; }
    public bool IsMet(EffectContext context) => false;

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return false;
        var subject = Attached ? source.AttachedTo : source.Id;
        if (subject is not { IsValid: true } || !subjects.Contains(subject.Value)
            || context.State.Cards.TryGet(subject.Value) is not { Zone.Kind: ZoneKind.Battlefield } participant
            || (!OrBlocks && !participant.IsAttacking)) return false;
        return CombatPartnerTriggers.PartnerMatches(context.State, participant, context.Controller, Partner);
    }

    public string Describe() => Attached ? "the equipped or enchanted creature blocked or became blocked"
        : OrBlocks ? "this creature blocked or became blocked" : "this creature became blocked";
}

/// <summary>Rampage N: +N/+N until end of turn for each creature blocking it beyond the first, counted on resolution (CR 702.23b).</summary>
internal sealed class RampageEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => string.Create(CultureInfo.InvariantCulture, $"rampage:{Amount}");
    public override string Describe() => $"gets +{Amount}/+{Amount} until end of turn for each creature blocking it beyond the first";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } source) return;
        var blockers = source.BlockedBy.Count(id => ctx.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield });
        var bonus = Amount * Math.Max(0, blockers - 1);
        if (bonus == 0) return;
        var tag = ctx.Resolution.Source.ToString();
        ctx.Runtime.AddCounterModifier(source.Id, new StatModifier("power", bonus, tag, ctx.State.TurnNumber));
        ctx.Runtime.AddCounterModifier(source.Id, new StatModifier("toughness", bonus, tag, ctx.State.TurnNumber));
        ctx.Log($"{MagicCardNames.Name(ctx, source)} gets +{bonus}/+{bonus} until end of turn (rampage).");
    }
}

/// <summary>Flanking (CR 702.25a): each creature without flanking blocking the source gets -1/-1 until end of turn.</summary>
internal sealed class FlankingEffect : EffectComponent
{
    public override string Id => "flanking";
    public override string Describe() => "each blocking creature without flanking gets -1/-1 until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var tag = "flanking:" + ctx.Resolution.Source;
        foreach (var id in source.BlockedBy.ToArray())
        {
            if (ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } blocker
                || MagicRules.HasBlockingKeyword(ctx.State, blocker, MagicKeywords.Flanking)) continue;
            ctx.Runtime.AddCounterModifier(blocker.Id, new StatModifier("power", -1, tag, ctx.State.TurnNumber));
            ctx.Runtime.AddCounterModifier(blocker.Id, new StatModifier("toughness", -1, tag, ctx.State.TurnNumber));
            ctx.Log($"{MagicCardNames.Name(ctx, blocker)} gets -1/-1 until end of turn (flanking).");
        }
    }
}

internal enum HostAction { Destroy, Pump, Keyword, DamageDefendingPlayer, DoublePower }

/// <summary>An attached Aura/Equipment trigger's "it ..." instruction acts on the creature it enchants/equips.</summary>
internal sealed class AttachedHostEffect(HostAction action, int power = 0, int toughness = 0, string? keyword = null) : EffectComponent
{
    internal HostAction Action { get; } = action;
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal string? Keyword { get; } = keyword;
    public override string Id => $"attached-host:{Action}:{Power}:{Toughness}:{Keyword}";
    public override string Describe() => Action switch
    {
        HostAction.Destroy => "destroy the enchanted or equipped creature",
        HostAction.Pump => FormattableString.Invariant($"the enchanted or equipped creature gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn"),
        HostAction.DamageDefendingPlayer => $"the enchanted or equipped creature deals {Power} damage to defending player",
        HostAction.DoublePower => "double the enchanted or equipped creature's power until end of turn",
        _ => $"the enchanted or equipped creature gains {Keyword} until end of turn",
    };

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source
            || source.AttachedTo is not { } hostId || ctx.State.Cards.TryGet(hostId) is not { Zone.Kind: ZoneKind.Battlefield } host) return;
        switch (Action)
        {
            case HostAction.Destroy:
                ctx.Runtime.DestroyPermanent(host.Id, MagicCardNames.Name(ctx, source));
                break;
            case HostAction.Pump:
                if (Power != 0) ctx.Runtime.AddCounterModifier(host.Id, new StatModifier("power", Power, source.Id.ToString(), ctx.State.TurnNumber));
                if (Toughness != 0) ctx.Runtime.AddCounterModifier(host.Id, new StatModifier("toughness", Toughness, source.Id.ToString(), ctx.State.TurnNumber));
                break;
            case HostAction.DamageDefendingPlayer:
                if (Power > 0 && DefendingPlayer.Of(ctx) is { IsValid: true } defending)
                    ctx.Runtime.DealDamageToPlayer(new PlayerDamage(host.Id, host.Controller, defending, Power));
                break;
            case HostAction.DoublePower:
                var hostPower = MagicRules.PowerOf(ctx.State, host);
                if (hostPower != 0)
                    ctx.Runtime.AddCounterModifier(host.Id, new StatModifier("power", hostPower, source.Id.ToString(), ctx.State.TurnNumber));
                break;
            default:
                if (Keyword is not null) GrantKeywordUntilEndOfTurnEffect.TryGrant(host, Keyword, ctx.State.TurnNumber);
                break;
        }
    }
}

internal enum BlockersEffectKind { Damage, Pump }

/// <summary>"it deals N damage to each creature blocking it" / "each creature blocking it gets -1/-1 until end of turn".</summary>
internal sealed class BlockersEffect(BlockersEffectKind kind, int amount, int amount2 = 0) : EffectComponent
{
    internal BlockersEffectKind Kind { get; } = kind;
    internal int Amount { get; } = amount;
    internal int Amount2 { get; } = amount2;
    public override string Id => $"blockers:{Kind}:{Amount}:{Amount2}";
    public override string Describe() => Kind == BlockersEffectKind.Damage
        ? $"deals {Amount} damage to each creature blocking it"
        : FormattableString.Invariant($"each creature blocking it gets {Amount:+#;-#;0}/{Amount2:+#;-#;0} until end of turn");

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source) return;
        var attached = source.AttachedTo is not null;
        if (CombatPartnerTriggers.Participant(ctx.State, source, attached) is not { } participant
            || !participant.IsAttacking) return;
        var origin = ctx.Resolution.Source.ToString();
        foreach (var blockerId in participant.BlockedBy.ToArray())
            if (ctx.State.Cards.TryGet(blockerId) is { Zone.Kind: ZoneKind.Battlefield } blocker)
            {
                if (Kind == BlockersEffectKind.Damage)
                    MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, participant.Id, blocker.Id, Amount,
                        MagicCardNames.Name(ctx, participant));
                else
                {
                    if (Amount != 0) ctx.Runtime.AddCounterModifier(blocker.Id, new StatModifier("power", Amount, origin, ctx.State.TurnNumber));
                    if (Amount2 != 0) ctx.Runtime.AddCounterModifier(blocker.Id, new StatModifier("toughness", Amount2, origin, ctx.State.TurnNumber));
                }
            }
    }
}

/// <summary>
/// "Whenever ~ attacks and isn't blocked, ..." (CR 509.1h/509.3d): collected once after blockers are declared, for each attacking
/// creature that no creature blocks.
/// </summary>
internal static class UnblockedTriggers
{
    private static IEnumerable<string> Heads(string name) =>
        new[] { name, "this creature" }.Concat(name.Contains(',') ? [name[..name.IndexOf(',')]] : [])
            .Select(subject => $"Whenever {subject} attacks and isn't blocked, ");

    internal const string TeamHead = "Whenever one or more creatures an opponent controls attack you and aren't blocked, ";

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        foreach (var head in Heads(card.Name))
            if (text.StartsWith(head, StringComparison.Ordinal) && body(text[head.Length..]) is { } effects)
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnBecomesBlocked, [], [], effects, text,
                    [new SelfUnblockedCondition()], needsOnBattlefield: true, step: "");
        // "Whenever one or more creatures an opponent controls attack you and aren't blocked, that player
        // draws three cards and gains control of Coveted Jewel. Untap it." (Coveted Jewel), including
        // the "this artifact" self-reference wording.
        var teamBody = text.StartsWith(TeamHead, StringComparison.Ordinal) ? text[TeamHead.Length..] : null;
        if (teamBody is not null
            && (teamBody == $"that player draws three cards and gains control of {card.Name}. Untap it."
                || teamBody == "that player draws three cards and gains control of this artifact. Untap it."))
            return new TriggeredAbility(id, TeamHead.TrimEnd(' ', ','), TriggerType.OnBecomesBlocked, [], [],
                [new EventPlayerDrawEffect(3), new GainControlOfSourceByEventPlayerEffect(), new UntapSourceEffect()], text,
                [new AttackedYouUnblockedCondition()], needsOnBattlefield: true, step: "");
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnBecomesBlocked, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [SelfUnblockedCondition] }
        && Heads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } match
        && ExactTriggerBody.Matches(ability.Text[match.Length..], definition.Name, ability.Effects)
        || ability is { Trigger: TriggerType.OnBecomesBlocked, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [AttackedYouUnblockedCondition] }
        && ability.Text.StartsWith(TeamHead, StringComparison.Ordinal)
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id, _ => null)
            is { } again && again.Effects.Select(effect => effect.Id).SequenceEqual(ability.Effects.Select(effect => effect.Id));
}

/// <summary>One or more of an opponent's creatures attacked this permanent's controller and weren't blocked.</summary>
internal sealed class AttackedYouUnblockedCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        context.State.PhaseContext is MagicCombatContext combat
        && subjects.Any(id => context.State.Cards.TryGet(id) is { } attacker
            && attacker.Controller != context.Controller && combat.DefenderOf(id) == context.Controller);

    public string Describe() => "one or more creatures an opponent controls attack you and aren't blocked";
}

/// <summary>"... gains control of ~": the event player takes permanent control of the source.</summary>
internal sealed class GainControlOfSourceByEventPlayerEffect : EffectComponent
{
    public override string Id => "gain-control-of-source-by-event-player";
    public override string Describe() => "that player gains control of this permanent";

    public override void Resolve(EffectContext context)
    {
        if (EventPlayer.Of(context) is { } player
            && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
        {
            source.Controller = player;
            context.Log($"{player} gains control of {MagicCardNames.Name(context, source)}.");
        }
    }
}

/// <summary>The source is an attacking creature no creature blocked.</summary>
internal sealed class SelfUnblockedCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects.Contains(context.Resolution.Source)
        && context.State.Cards.TryGet(context.Resolution.Source) is { IsAttacking: true, HasBeenBlocked: false, BlockedBy.Count: 0 };

    public string Describe() => "this creature attacked and was not blocked";
}
