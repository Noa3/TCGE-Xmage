// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An instruction for every permanent a printed description admits: "Destroy all tapped creatures.", "Creatures your
/// opponents control get -2/-2 until end of turn.", "Tap all other creatures.", "Return all nonland permanents to their
/// owners' hands.", "Put a +1/+1 counter on each artifact creature you control.". The set is fixed as the instruction
/// resolves (CR 611.2c, 608.2h); "other" leaves the source out. Untargeted, so it never fizzles.
/// </summary>
internal static partial class SubjectGroup
{
    internal enum Kind { Destroy, DestroyNoRegeneration, Stats, Tap, Untap, Bounce, Exile, Counter, Keyword, Regenerate }

    [GeneratedRegex(@"\A(?<verb>destroy|tap|untap|exile) (?:all|each) (?<subject>[a-zA-Z ,'-]+?)(?<noregen>\. They can't be regenerated)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VerbAll();

    [GeneratedRegex(@"\Areturn all (?<subject>[a-zA-Z ,'-]+?) to their owners?' hands\z", RegexOptions.CultureInvariant)]
    private static partial Regex BounceAll();

    [GeneratedRegex(@"\A(?:all |each )?(?<subject>[a-zA-Z ,'-]+?) gets? (?<p>[+-]\d+)/(?<t>[+-]\d+)(?: and gains? (?<kw>[a-z ,]+?))? until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex StatsAll();

    [GeneratedRegex(@"\A(?:all |each )?(?<subject>[a-zA-Z ,'-]+?) gains? (?<kw>[a-z ,]+?) until end of turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeywordAll();

    [GeneratedRegex(@"\Aput (?<n>a|an|one|two|three) (?<counter>\+1/\+1|-1/-1) counters? on each (?<subject>[a-zA-Z ,'-]+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterEach();

    [GeneratedRegex(@"\Aregenerate (?:all|each) (?<subject>[a-zA-Z ,'-]+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex RegenerateEach();

    /// <summary>The group instruction of one lower-case clause without its final period, or null.</summary>
    internal static IEffect? Read(string clause)
    {
        if (VerbAll().Match(clause) is { Success: true } verb && Subject(Plural(verb.Groups["subject"].Value)) is var (subject, other) && subject is not null)
            return new SubjectGroupEffect(verb.Groups["verb"].Value switch
            {
                "destroy" => verb.Groups["noregen"].Success ? Kind.DestroyNoRegeneration : Kind.Destroy,
                "tap" => Kind.Tap,
                "untap" => Kind.Untap,
                _ => Kind.Exile,
            }, subject, other);
        if (BounceAll().Match(clause) is { Success: true } bounce && Subject(Plural(bounce.Groups["subject"].Value)) is var (bounced, bounceOther)
            && bounced is not null)
            return new SubjectGroupEffect(Kind.Bounce, bounced, bounceOther);
        if (RegenerateEach().Match(clause) is { Success: true } regenerate
            && Subject(Plural(regenerate.Groups["subject"].Value)) is var (regenerated, regenerateOther)
            && regenerated is not null && PermanentSubject.IsCreatureSubject(regenerated))
            return new SubjectGroupEffect(Kind.Regenerate, regenerated, regenerateOther);
        if (CounterEach().Match(clause) is { Success: true } counter && Subject(counter.Groups["subject"].Value) is var (countered, counterOther)
            && countered is not null)
            return new SubjectGroupEffect(Kind.Counter, countered, counterOther)
            {
                Counter = counter.Groups["counter"].Value,
                Amount = counter.Groups["n"].Value switch { "two" => 2, "three" => 3, _ => 1 },
            };
        if (StatsAll().Match(clause) is { Success: true } stats && Plural(stats.Groups["subject"].Value) is var statSubject
            && statSubject != stats.Groups["subject"].Value | clause.StartsWith("each ", StringComparison.Ordinal)
            && Subject(statSubject) is var (pumped, pumpOther) && pumped is not null && PermanentSubject.IsCreatureSubject(pumped)
            && (!stats.Groups["kw"].Success || Keywords(stats.Groups["kw"].Value) is not null))
            return new SubjectGroupEffect(Kind.Stats, pumped, pumpOther)
            {
                Power = int.Parse(stats.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture),
                Toughness = int.Parse(stats.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture),
                Keyword = stats.Groups["kw"].Success ? stats.Groups["kw"].Value : null,
            };
        if (KeywordAll().Match(clause) is { Success: true } keyword && Plural(keyword.Groups["subject"].Value) is var keywordSubject
            && keywordSubject != keyword.Groups["subject"].Value | clause.StartsWith("each ", StringComparison.Ordinal)
            && Subject(keywordSubject) is var (granted, grantOther) && granted is not null
            && Keywords(keyword.Groups["kw"].Value) is not null)
            return new SubjectGroupEffect(Kind.Keyword, granted, grantOther) { Keyword = keyword.Groups["kw"].Value };
        return null;
    }

    // "first strike and deathtouch", "flying, first strike, and lifelink": each one grantable.
    internal static string[]? Keywords(string text)
    {
        var parts = text.Replace(", and ", ", ", StringComparison.Ordinal).Replace(" and ", ", ", StringComparison.Ordinal)
            .Split(", ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && parts.All(SourceSelfBody.IsGrantable) ? parts : null;
    }

    // "tapped creatures" -> "tapped creature"; "creatures you control" -> "creature you control".
    private static string Plural(string subject)
    {
        foreach (var (plural, single) in new[]
                 {
                     ("creatures", "creature"), ("tokens", "token"), ("artifacts", "artifact"), ("enchantments", "enchantment"), ("lands", "land"),
                     ("permanents", "permanent"), ("planeswalkers", "planeswalker"),
                 })
        {
            var at = subject.IndexOf(plural, StringComparison.Ordinal);
            if (at >= 0 && (at + plural.Length == subject.Length || subject[at + plural.Length] == ' '))
                subject = subject[..at] + single + subject[(at + plural.Length)..];
        }
        return subject;
    }

    internal static (string? Subject, bool Other) Subject(string text)
    {
        var other = text.StartsWith("other ", StringComparison.Ordinal);
        if (other) text = text["other ".Length..];
        else if (text.Contains(" other ", StringComparison.Ordinal)) return (null, false);
        return PermanentSubject.Read(text) is not null ? (text, other) : (null, false);
    }
}

internal sealed class SubjectGroupEffect(SubjectGroup.Kind kind, string subject, bool other) : EffectComponent
{
    internal SubjectGroup.Kind Kind { get; } = kind;
    internal string Subject { get; } = subject;
    internal bool Other { get; } = other;
    internal int Power { get; init; }
    internal int Toughness { get; init; }
    internal string? Keyword { get; init; }
    internal string Counter { get; init; } = MagicCounters.PlusOnePlusOne;
    internal int Amount { get; init; } = 1;

    public override string Id => $"group:{Kind}:{Subject}:{Other}:{Power}:{Toughness}:{Keyword}:{Counter}:{Amount}";

    public override string Describe() => Kind switch
    {
        SubjectGroup.Kind.Stats => $"each {(Other ? "other " : "")}{Subject} gets {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn",
        SubjectGroup.Kind.Keyword => $"each {(Other ? "other " : "")}{Subject} gains {Keyword} until end of turn",
        SubjectGroup.Kind.Counter => $"put {Amount} {Counter} counter(s) on each {(Other ? "other " : "")}{Subject}",
        _ => $"{Kind.ToString().ToLowerInvariant()} each {(Other ? "other " : "")}{Subject}",
    };

    public override void Resolve(EffectContext context)
    {
        if (PermanentSubject.Read(Subject) is not { } test) return;
        var source = context.Resolution.Source;
        // CR 608.2h: the affected set is determined once, then each permanent is changed.
        var affected = context.State.Battlefields
            .Where(card => !(Other && card.Id == source) && test(context.State, card, context.Controller))
            .Select(card => card.Id).ToArray();
        foreach (var id in affected)
        {
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) continue;
            switch (Kind)
            {
                case SubjectGroup.Kind.Destroy:
                case SubjectGroup.Kind.DestroyNoRegeneration:
                    context.Runtime.DestroyPermanent(id, Describe(), Kind == SubjectGroup.Kind.Destroy);
                    break;
                case SubjectGroup.Kind.Tap:
                    if (!card.IsTapped) context.Runtime.Tap(id);
                    break;
                case SubjectGroup.Kind.Untap:
                    if (card.IsTapped) context.Runtime.Untap(id);
                    break;
                case SubjectGroup.Kind.Bounce:
                    context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, card.Owner));
                    break;
                case SubjectGroup.Kind.Exile:
                    context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, card.Owner));
                    break;
                case SubjectGroup.Kind.Counter:
                    context.Runtime.AddCounter(id, Counter, Amount);
                    break;
                case SubjectGroup.Kind.Stats:
                    new ModifyStatsEffect(Power, Toughness, "until end of turn").ApplyTo(context, card);
                    foreach (var keyword in Keyword is null ? [] : SubjectGroup.Keywords(Keyword) ?? [])
                        GrantKeywordUntilEndOfTurnEffect.TryGrant(card, keyword, context.State.TurnNumber);
                    break;
                case SubjectGroup.Kind.Keyword:
                    foreach (var keyword in SubjectGroup.Keywords(Keyword!) ?? [])
                        GrantKeywordUntilEndOfTurnEffect.TryGrant(card, keyword, context.State.TurnNumber);
                    break;
                case SubjectGroup.Kind.Regenerate:
                    RegenerateTargetEffect.GrantShield(context.State, card);
                    break;
            }
        }
        context.Log($"{char.ToUpperInvariant(Describe()[0])}{Describe()[1..]} ({affected.Length}).");
    }
}

/// <summary>"~ deals N damage to each &lt;creature description&gt; [and each player / opponent]": one damage event per object (CR 120.3).</summary>
internal sealed class SubjectDamageSweepEffect(int amount, string subject, bool other, string? players) : EffectComponent
{
    internal int Amount { get; } = amount;
    internal string Subject { get; } = subject;
    internal bool Other { get; } = other;
    internal string? Players { get; } = players;
    public override string Id => $"subject-sweep:{Amount}:{Subject}:{Other}:{Players}";
    public override string Describe() => $"deals {Amount} damage to each {(Other ? "other " : "")}{Subject}{(Players is null ? "" : $" and each {Players}")}";

    public override void Resolve(EffectContext context)
    {
        if (PermanentSubject.Read(Subject) is not { } test) return;
        var source = context.Resolution.Source;
        var hit = context.State.Battlefields.Where(card => !(Other && card.Id == source) && test(context.State, card, context.Controller))
            .Select(card => card.Id).ToArray();
        if (hit.Length > 0) MagicRules.DealSourceDamageToPermanents(context.State, context.Runtime, source, hit, Amount, Describe());
        if (Players is null) return;
        foreach (var player in context.State.Players.Where(player => !player.HasLost
                     && (Players == "player" || player.Id != context.Controller)).Select(player => player.Id).ToArray())
            context.Runtime.DealDamageToPlayer(new PlayerDamage(source, context.Controller, player, Amount));
    }
}
