// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever ~ blocks a creature, ...", "Whenever ~ becomes blocked by a &lt;creature&gt;, ..." and "Whenever ~ blocks or
/// becomes blocked by a &lt;creature&gt;, ..." with a body about the creature in combat with the source (or the host of an
/// attached Aura/Equipment): the creatures in <see cref="CardInstance.BlockedBy"/> when the trigger resolves.
/// </summary>
internal static partial class CombatPartnerTriggers
{
    [GeneratedRegex(@"\A(?:Whenever|When) (?<subject>.+?) (?<verb>blocks or becomes blocked|becomes blocked)(?: by (?<qualifier>[^,]+))?, (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlockedHead();

    [GeneratedRegex(@"\A(?:Whenever|When) (?<subject>.+?) blocks a creature, (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlocksCreatureHead();

    [GeneratedRegex(@"\A(?:Whenever|When) (?<subject>.+?) blocks (?<qualifier>a creature (?:with|without|that) [^,]+), (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlocksQualifiedCreatureHead();

    [GeneratedRegex(@"\A(?<who>.+) deals (?<n>\d+) damage to that creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DamageBody();

    [GeneratedRegex(@"\A(?<who>.+) deals (?<n>\d+) damage to that creature and (?<n2>\d+) damage to that creature's controller\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DamagePartnerAndControllerBody();

    [GeneratedRegex(@"\A(?<who>.+) deals (?<n>\d+) damage to that creature's controller\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControllerDamageBody();

    [GeneratedRegex(@"\A(?<who>.+) deals damage to that creature's controller equal to (?<whose>.+)'s power\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControllerPowerDamageBody();

    [GeneratedRegex(@"\Athat creature gets (?<p>[+-]\d+)/(?<t>[+-]\d+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PartnerPumpBody();

    [GeneratedRegex(@"\Aput (?<n>a|an|one|two|three|four|\d+) (?<kind>[+-]\d+/[+-]\d+|[a-z]+) counters? on that creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PartnerCounterBody();

    [GeneratedRegex(@"\Athat creature gains (?<kw>[a-z ]+?) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PartnerGainsKeywordBody();

    [GeneratedRegex(@"\Athat creature loses (?<kw>[a-z ]+?) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PartnerLosesKeywordBody();

    [GeneratedRegex(@"\Athat creature's controller loses (?<n>\d+) life and you gain (?<gain>\d+) life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControllerLoseAndGainBody();

    [GeneratedRegex(@"\Athat creature's controller loses (?<n>\d+) life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControllerLosesLifeBody();

    internal enum Head { BlocksCreature, BecomesBlocked, Either }

    internal sealed record ParsedHead(Head Kind, bool Attached, string? Partner, string Body, string Subject);

    private static bool IsAttachment(IReadOnlyList<string> types) => types.Any(type =>
        type.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(word => word is "Aura" or "Equipment"));

    internal static bool IsSelfSubject(string subject, string name) =>
        subject == name || (name.Contains(',') && subject == name[..name.IndexOf(',')])
        || subject is "this creature" or "this permanent" or "this artifact" or "this enchantment" or "this land"
            or "this Vehicle" or "this Equipment" or "this Saga" or "this Spacecraft";

    internal static bool TrySubject(string subject, string name, IReadOnlyList<string> types, out bool attached)
    {
        attached = false;
        if (subject is "enchanted creature" or "equipped creature")
        {
            if (!IsAttachment(types)) return false;
            attached = true;
            return true;
        }
        return IsSelfSubject(subject, name);
    }

    /// <summary>
    /// Normalizes the printed qualifier after "by"/"blocks" to a PermanentSubject description. Null with true means any
    /// creature (the ordinary "a creature" wording); false means the shape is not understood and must be refused.
    /// </summary>
    internal static bool TryNormalizePartner(string? raw, out string? normalized)
    {
        normalized = null;
        if (raw is null) return true;
        var text = raw.Trim();
        if (text.StartsWith("one or more ", StringComparison.OrdinalIgnoreCase)) text = text["one or more ".Length..];
        if (text.StartsWith("another ", StringComparison.OrdinalIgnoreCase)) text = text["another ".Length..];
        if (text.StartsWith("a ", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        else if (text.StartsWith("an ", StringComparison.OrdinalIgnoreCase)) text = text[3..];
        if (text.EndsWith(" creature", StringComparison.Ordinal) || text == "creature")
        {
            var singular = ForEachCount.SingularSubject(text) ?? text;
            if (singular == "creature") return true;
            text = singular;
        }
        else
        {
            text = ForEachCount.SingularSubject(text) ?? text;
            if (text == "creature") return true;
        }
        if (PermanentSubject.Read(text) is null) return false;
        normalized = text;
        return true;
    }

    internal static ParsedHead? ParseHead(string text, string name, IReadOnlyList<string> types)
    {
        Match match;
        Head kind;
        string? qualifier;
        if ((match = BlockedHead().Match(text)).Success)
        {
            kind = match.Groups["verb"].Value == "blocks or becomes blocked" ? Head.Either : Head.BecomesBlocked;
            qualifier = match.Groups["qualifier"].Success ? match.Groups["qualifier"].Value : null;
            // A plain "becomes blocked, <self body>" is BlockedTriggers' shape, not a partner body.
            if (qualifier is null) return null;
        }
        else if ((match = BlocksQualifiedCreatureHead().Match(text)).Success)
        {
            kind = Head.BlocksCreature;
            qualifier = match.Groups["qualifier"].Value;
        }
        else if ((match = BlocksCreatureHead().Match(text)).Success)
        {
            kind = Head.BlocksCreature;
            qualifier = null;
        }
        else return null;
        if (!TrySubject(match.Groups["subject"].Value, name, types, out var attached)) return null;
        if (!TryNormalizePartner(qualifier, out var partner)) return null;
        return new ParsedHead(kind, attached, partner, match.Groups["body"].Value, match.Groups["subject"].Value);
    }

    private static int Number(string word) => word switch
    {
        "a" or "an" or "one" => 1,
        "two" => 2, "three" => 3, "four" => 4,
        "-1" => -1, "-2" => -2,
        _ => int.TryParse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : 0,
    };

    private static bool IsSelf(string who, string name) =>
        who == name || (name.Contains(',') && who == name[..name.IndexOf(',')]) || who is "it" or "this creature";

    private static PartnerEffect? Body(string name, string body)
    {
        var text = body.Trim();
        if (text == "that creature doesn't untap during its controller's next untap step.") return new(PartnerAction.Freeze);
        if (text == "tap that creature. That creature doesn't untap during its controller's next untap step.") return new(PartnerAction.TapFreeze);
        if (text == "destroy that creature.") return new(PartnerAction.Destroy);
        if (text == "destroy that creature. It can't be regenerated.") return new(PartnerAction.DestroyNoRegen);
        if (text is "destroy that creature at end of combat." or "destroy the other creature at end of combat.")
            return new(PartnerAction.DestroyAtEndOfCombat);
        var shortName = name.Contains(',') ? name[..name.IndexOf(',')] : name;
        if (text == "destroy both creatures." || text == $"destroy that creature and {name}." || text == $"destroy that creature and {shortName}.")
            return new(PartnerAction.DestroyBoth);
        if (text == $"destroy {name} at end of combat." || text == $"destroy {shortName} at end of combat.")
            return new(PartnerAction.DestroyParticipantAtEndOfCombat);
        if (text == "return that creature to its owner's hand at end of combat.")
            return new(PartnerAction.ReturnAtEndOfCombat);
        if (text == "that creature's controller draws a card.") return new(PartnerAction.ControllerDraw);
        if (text == "put that creature on top of its owner's library.") return new(PartnerAction.MoveTop);
        if (text == "destroy that creature. You gain life equal to that creature's toughness.")
            return new(PartnerAction.DestroyGainToughness);
        if (text == "that creature can't be regenerated this turn.") return new(PartnerAction.CannotRegenerate);
        if (DamageBody().Match(text) is { Success: true } damage && IsSelf(damage.Groups["who"].Value, name)
            && int.TryParse(damage.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
            && amount is > 0 and < 100)
            return new(PartnerAction.Damage, amount);
        if (DamagePartnerAndControllerBody().Match(text) is { Success: true } both && IsSelf(both.Groups["who"].Value, name)
            && int.TryParse(both.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var first)
            && int.TryParse(both.Groups["n2"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var second)
            && first is > 0 and < 100 && second is > 0 and < 100)
            return new(PartnerAction.DamageAndController, first, second);
        if (ControllerDamageBody().Match(text) is { Success: true } controllerDamage && IsSelf(controllerDamage.Groups["who"].Value, name)
            && int.TryParse(controllerDamage.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var toController)
            && toController is > 0 and < 100)
            return new(PartnerAction.ControllerDamage, toController);
        if (ControllerPowerDamageBody().Match(text) is { Success: true } powerDamage
            && IsSelf(powerDamage.Groups["who"].Value, name) && IsSelf(powerDamage.Groups["whose"].Value, name))
            return new(PartnerAction.ControllerPowerDamage);
        if (PartnerPumpBody().Match(text) is { Success: true } pump
            && int.TryParse(pump.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power)
            && int.TryParse(pump.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var toughness))
            return new(PartnerAction.Pump, power, toughness);
        if (PartnerCounterBody().Match(text) is { Success: true } counter
            && Number(counter.Groups["n"].Value) is > 0 and < 100 and var count)
        {
            var kind = counter.Groups["kind"].Value switch
            {
                "+1/+1" => MagicCounters.PlusOnePlusOne,
                "-1/-1" => MagicCounters.MinusOneMinusOne,
                _ => counter.Groups["kind"].Value,
            };
            return new(PartnerAction.Counter, count, 0, kind);
        }
        if (ControllerLoseAndGainBody().Match(text) is { Success: true } drain
            && int.TryParse(drain.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var drainLife)
            && int.TryParse(drain.Groups["gain"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var drainGain)
            && drainLife is > 0 and < 100 && drainGain is > 0 and < 100)
            return new(PartnerAction.ControllerLoseAndGain, drainLife, drainGain);
        if (text == "that creature can't attack during its controller's next turn.")
            return new(PartnerAction.CannotAttackNextTurn);
        if (text == "destroy all Auras attached to that creature.")
            return new(PartnerAction.DestroyAttachedAuras);
        if (ControllerLosesLifeBody().Match(text) is { Success: true } lose
            && int.TryParse(lose.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var life) && life is > 0 and < 100)
            return new(PartnerAction.ControllerLoseLife, life);
        if (PartnerGainsKeywordBody().Match(text) is { Success: true } gains
            && KeywordGrants.Parse(gains.Groups["kw"].Value) is { Count: > 0 } keywords
            && keywords.All(SourceSelfBody.IsGrantable))
            return new(PartnerAction.GainKeyword, 0, 0, string.Join(',', keywords));
        if (PartnerLosesKeywordBody().Match(text) is { Success: true } loses
            && LoseSourceKeywordEffect.RemovableKeywords.Contains(loses.Groups["kw"].Value, StringComparer.OrdinalIgnoreCase))
            return new(PartnerAction.LoseKeyword, 0, 0, loses.Groups["kw"].Value);
        return null;
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (ParseHead(text, card.Name, card.Types) is not { } head) return null;
        if (Body(card.Name, head.Body) is not { } effect) return null;
        effect = effect.WithContext(head.Attached, head.Partner);
        var condition = head.Kind == Head.BlocksCreature
            ? (IEventAwareCondition)new SelfBlockCondition(head.Partner, head.Attached)
            : new SelfBecameBlockedCondition(head.Kind == Head.Either, head.Partner, head.Attached);
        return new TriggeredAbility(id, text[..text.IndexOf(',')], head.Kind == Head.BlocksCreature ? TriggerType.OnBlocks : TriggerType.OnBecomesBlocked,
            [], [], [effect], text, [condition], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0, Effects: [PartnerEffect actual] }) return false;
        if (ParseHead(ability.Text, definition.Name, definition.Types) is not { } head || Body(definition.Name, head.Body) is not { } expected) return false;
        expected = expected.WithContext(head.Attached, head.Partner);
        if (expected.Id != actual.Id) return false;
        return head.Kind switch
        {
            Head.BlocksCreature => ability is { Trigger: TriggerType.OnBlocks, Conditions: [SelfBlockCondition condition] }
                && condition.Attached == head.Attached && condition.Partner == head.Partner,
            _ => ability is { Trigger: TriggerType.OnBecomesBlocked, Conditions: [SelfBecameBlockedCondition condition2] }
                && condition2.OrBlocks == (head.Kind == Head.Either) && condition2.Attached == head.Attached
                && condition2.Partner == head.Partner,
        };
    }

    private static bool IsCombatPartner(MatchState state, CardInstanceId id, out CardInstance card)
    {
        if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } found
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))
        {
            card = found;
            return true;
        }
        card = null!;
        return false;
    }

    internal static bool PartnerMatches(MatchState state, CardInstance participant, PlayerId chooser, string? partner)
    {
        if (participant.BlockedBy.Count == 0) return false;
        if (partner is null) return participant.BlockedBy.Any(id => IsCombatPartner(state, id, out _));
        if (PermanentSubject.Read(partner) is not { } test) return false;
        return participant.BlockedBy.Any(id => IsCombatPartner(state, id, out var other) && test(state, other, chooser));
    }

    internal static CardInstance? Participant(MatchState state, CardInstance source, bool attached) =>
        attached ? source.AttachedTo is { } host && state.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield } creature ? creature : null
            : source.Zone.Kind == ZoneKind.Battlefield ? source : null;

    internal static IEnumerable<CardInstance> Partners(EffectContext context, CardInstance source, bool attached, string? partner)
    {
        if (Participant(context.State, source, attached) is not { } participant) yield break;
        var test = partner is null ? null : PermanentSubject.Read(partner);
        if (partner is not null && test is null) yield break;
        foreach (var id in participant.BlockedBy.ToArray())
            if (IsCombatPartner(context.State, id, out var other)
                && (test is null || test(context.State, other, context.Controller)))
                yield return other;
    }
}

internal enum PartnerAction
{
    Freeze, TapFreeze, Damage, Destroy, DestroyNoRegen, DestroyAtEndOfCombat, DestroyBoth, Pump, Counter,
    ControllerLoseLife, ControllerDamage, ControllerPowerDamage, ControllerDraw, MoveTop, DestroyGainToughness,
    DamageAndController, DestroyParticipantAtEndOfCombat, ReturnAtEndOfCombat, CannotRegenerate, GainKeyword, LoseKeyword,
    ControllerLoseAndGain, CannotAttackNextTurn, DestroyAttachedAuras,
}

/// <summary>"That creature can't attack during its controller's next turn.": stamped with that turn's number so it does
/// not stop an additional combat in the current turn and does not expire before the named turn begins.</summary>
internal static class CannotAttackOnTurnEffect
{
    internal const string Kind = "magic.cannot-attack-on-turn";

    internal static bool Bars(MatchState state, CardInstance card) =>
        card.TurnBound.Any(effect => effect.Kind == Kind
            && effect.Keyword == state.TurnNumber.ToString(CultureInfo.InvariantCulture));
}

/// <summary>Acts on each qualifying creature in combat with the source (or the host of an attached Aura/Equipment).</summary>
internal sealed class PartnerEffect(PartnerAction action, int amount = 0, int amount2 = 0, string? kind = null,
    bool attached = false, string? partner = null) : EffectComponent
{
    internal PartnerAction Action { get; } = action;
    internal int Amount { get; } = amount;
    internal int Amount2 { get; } = amount2;
    internal string? Kind { get; } = kind;
    internal bool Attached { get; } = attached;
    internal string? Partner { get; } = partner;
    internal PartnerEffect WithContext(bool connectedToHost, string? qualifier) => new(Action, Amount, Amount2, Kind, connectedToHost, qualifier);
    public override string Id => $"combat-partner:{Action}:{Amount}"
        + (Amount2 != 0 ? ":" + Amount2.ToString(CultureInfo.InvariantCulture) : string.Empty)
        + (Kind is not null ? ":" + Kind : string.Empty)
        + (Attached ? ":attached" : string.Empty)
        + (Partner is not null ? ":" + Partner : string.Empty);
    public override string Describe() => Action switch
    {
        PartnerAction.Freeze => "that creature doesn't untap during its controller's next untap step",
        PartnerAction.TapFreeze => "tap that creature; it doesn't untap during its controller's next untap step",
        PartnerAction.Damage => $"deals {Amount} damage to that creature",
        PartnerAction.DestroyNoRegen => "destroy that creature; it can't be regenerated",
        PartnerAction.DestroyAtEndOfCombat => "destroy that creature at end of combat",
        PartnerAction.DestroyBoth => "destroy both creatures",
        PartnerAction.Pump => FormattableString.Invariant($"that creature gets {Amount:+#;-#;0}/{Amount2:+#;-#;0} until end of turn"),
        PartnerAction.Counter => $"put {Amount} {Kind} counter(s) on that creature",
        PartnerAction.ControllerLoseLife => $"that creature's controller loses {Amount} life",
        PartnerAction.ControllerDamage => $"deals {Amount} damage to that creature's controller",
        PartnerAction.ControllerPowerDamage => "deals damage to that creature's controller equal to this creature's power",
        PartnerAction.ControllerDraw => "that creature's controller draws a card",
        PartnerAction.MoveTop => "put that creature on top of its owner's library",
        PartnerAction.DestroyGainToughness => "destroy that creature; gain life equal to its toughness",
        PartnerAction.DamageAndController => $"deals {Amount} damage to that creature and {Amount2} damage to its controller",
        PartnerAction.DestroyParticipantAtEndOfCombat => "destroy this creature at end of combat",
        PartnerAction.ReturnAtEndOfCombat => "return that creature to its owner's hand at end of combat",
        PartnerAction.CannotRegenerate => "that creature can't be regenerated this turn",
        PartnerAction.GainKeyword => $"that creature gains {Kind} until end of turn",
        PartnerAction.LoseKeyword => $"that creature loses {Kind} until end of turn",
        PartnerAction.ControllerLoseAndGain => $"that creature's controller loses {Amount} life and you gain {Amount2} life",
        PartnerAction.CannotAttackNextTurn => "that creature can't attack during its controller's next turn",
        PartnerAction.DestroyAttachedAuras => "destroy all Auras attached to that creature",
        _ => "destroy that creature",
    };

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source
            || CombatPartnerTriggers.Participant(ctx.State, source, Attached) is not { } participant) return;
        var partners = CombatPartnerTriggers.Partners(ctx, source, Attached, Partner).ToArray();
        var sourceName = MagicCardNames.Name(ctx, source);
        // "It deals ...": for an Aura or Equipment the instruction's subject is the host creature (CR 608.2c).
        var dealer = Attached ? participant : source;
        var dealerName = MagicCardNames.Name(ctx, dealer);
        switch (Action)
        {
            case PartnerAction.Freeze or PartnerAction.TapFreeze:
                foreach (var partner in partners)
                {
                    if (Action == PartnerAction.TapFreeze) ctx.Runtime.Tap(partner.Id);
                    var mark = new TurnBoundEffect(SkipTargetsNextUntapEffect.Kind, null, null);
                    if (!partner.TurnBound.Contains(mark)) partner.TurnBound.Add(mark);
                }
                break;
            case PartnerAction.Damage:
                foreach (var partner in partners)
                    MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, dealer.Id, partner.Id, Amount, dealerName);
                break;
            case PartnerAction.Destroy:
                foreach (var partner in partners) ctx.Runtime.DestroyPermanent(partner.Id, sourceName);
                break;
            case PartnerAction.DestroyNoRegen:
                foreach (var partner in partners) ctx.Runtime.DestroyPermanent(partner.Id, sourceName, allowRegeneration: false);
                break;
            case PartnerAction.DestroyAtEndOfCombat:
                if (partners.Length > 0) EndOfCombatDelayed.Schedule(ctx, EndOfCombatDelayed.DestroyThatCreature, partners);
                break;
            case PartnerAction.DestroyParticipantAtEndOfCombat:
                EndOfCombatDelayed.Schedule(ctx, EndOfCombatDelayed.DestroyThatCreature, [participant]);
                break;
            case PartnerAction.ReturnAtEndOfCombat:
                if (partners.Length > 0) EndOfCombatDelayed.Schedule(ctx, EndOfCombatDelayed.ReturnThatCreature, partners);
                break;
            case PartnerAction.DestroyBoth:
                foreach (var partner in partners) ctx.Runtime.DestroyPermanent(partner.Id, sourceName);
                ctx.Runtime.DestroyPermanent(participant.Id, sourceName);
                break;
            case PartnerAction.Pump:
                foreach (var partner in partners)
                {
                    var origin = ctx.Resolution.Source.ToString();
                    if (Amount != 0) ctx.Runtime.AddCounterModifier(partner.Id, new StatModifier("power", Amount, origin, ctx.State.TurnNumber));
                    if (Amount2 != 0) ctx.Runtime.AddCounterModifier(partner.Id, new StatModifier("toughness", Amount2, origin, ctx.State.TurnNumber));
                    ctx.Log($"{MagicCardNames.Name(ctx, partner)} gets {Amount:+#;-#;0}/{Amount2:+#;-#;0} until end of turn.");
                }
                break;
            case PartnerAction.Counter:
                foreach (var partner in partners) ctx.Runtime.AddCounter(partner.Id, Kind!, Amount);
                break;
            case PartnerAction.ControllerLoseLife:
                foreach (var partner in partners) ctx.Runtime.LoseLife(partner.Controller, Amount);
                break;
            case PartnerAction.ControllerDamage:
                foreach (var partner in partners)
                    if (Amount > 0) ctx.Runtime.DealDamageToPlayer(new PlayerDamage(dealer.Id, dealer.Controller, partner.Controller, Amount));
                break;
            case PartnerAction.ControllerPowerDamage:
                var power = Math.Max(0, MagicRules.PowerOf(ctx.State, dealer));
                foreach (var partner in partners)
                    if (power > 0) ctx.Runtime.DealDamageToPlayer(new PlayerDamage(dealer.Id, dealer.Controller, partner.Controller, power));
                break;
            case PartnerAction.ControllerDraw:
                foreach (var partner in partners) ctx.Runtime.DrawCard(partner.Controller);
                break;
            case PartnerAction.MoveTop:
                foreach (var partner in partners) ctx.Runtime.MoveCardToLibraryTop(partner.Id, partner.Owner);
                break;
            case PartnerAction.DestroyGainToughness:
                foreach (var partner in partners)
                {
                    var lastToughness = Math.Max(0, MagicRules.ToughnessOf(ctx.State, partner));
                    ctx.Runtime.DestroyPermanent(partner.Id, sourceName);
                    var toughness = ctx.State.Cards.TryGet(partner.Id) is { Zone.Kind: ZoneKind.Battlefield } surviving
                        ? Math.Max(0, MagicRules.ToughnessOf(ctx.State, surviving)) : lastToughness;
                    if (toughness > 0) ctx.Runtime.GainLife(ctx.Controller, toughness);
                }
                break;
            case PartnerAction.DamageAndController:
                foreach (var partner in partners)
                {
                    MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, dealer.Id, partner.Id, Amount, dealerName);
                    if (Amount2 > 0) ctx.Runtime.DealDamageToPlayer(new PlayerDamage(dealer.Id, dealer.Controller, partner.Controller, Amount2));
                }
                break;
            case PartnerAction.CannotRegenerate:
                foreach (var partner in partners)
                    if (!DamageAndPreventRegenerationEffect.Applies(ctx.State, partner))
                        partner.TurnBound.Add(new TurnBoundEffect(DamageAndPreventRegenerationEffect.RestrictionKind, null, ctx.State.TurnNumber));
                break;
            case PartnerAction.GainKeyword:
                foreach (var partner in partners)
                    foreach (var keyword in Kind!.Split(',', StringSplitOptions.RemoveEmptyEntries))
                        GrantKeywordUntilEndOfTurnEffect.TryGrant(partner, keyword, ctx.State.TurnNumber);
                break;
            case PartnerAction.LoseKeyword:
                foreach (var partner in partners) LoseSourceKeywordEffect.Apply(ctx.State, partner, Kind!);
                break;
            case PartnerAction.ControllerLoseAndGain:
                foreach (var partner in partners)
                {
                    ctx.Runtime.LoseLife(partner.Controller, Amount);
                    if (Amount2 > 0) ctx.Runtime.GainLife(ctx.Controller, Amount2);
                }
                break;
            case PartnerAction.CannotAttackNextTurn:
                foreach (var partner in partners)
                {
                    var targetTurn = DelayedTurns.NextTurnNumberOf(ctx.State, partner.Controller);
                    var key = targetTurn.ToString(CultureInfo.InvariantCulture);
                    var mark = new TurnBoundEffect(CannotAttackOnTurnEffect.Kind, key, targetTurn);
                    if (!partner.TurnBound.Any(entry => entry.Kind == mark.Kind && entry.Keyword == key))
                        partner.TurnBound.Add(mark);
                }
                break;
            case PartnerAction.DestroyAttachedAuras:
                foreach (var partner in partners)
                    foreach (var aura in ctx.State.Battlefields.Where(card => card.AttachedTo == partner.Id
                        && AuraAttachment.IsAura(MagicRules.CurrentTypeSymbols(ctx.State, card.Id))).ToArray())
                        ctx.Runtime.DestroyPermanent(aura.Id, sourceName);
                break;
        }
    }
}
