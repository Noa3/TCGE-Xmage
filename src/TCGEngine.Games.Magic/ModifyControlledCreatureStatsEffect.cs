// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public enum ControlledCreatureStatFilter
{
    All = 0,
    Flying = 1,
    Samurai = 2,
    WithCounters = 3,
    Subtype = 4,
}

/// <summary>A resolution-time creature group receives additive stats until this turn ends.</summary>
public sealed class ModifyControlledCreatureStatsEffect : EffectComponent
{
    public ModifyControlledCreatureStatsEffect(int power, int toughness)
        : this(power, toughness, ControlledCreatureStatFilter.All) { }

    public ModifyControlledCreatureStatsEffect(int power, int toughness, ControlledCreatureStatFilter filter)
        : this(power, toughness, filter, null) { }

    internal ModifyControlledCreatureStatsEffect(int power, int toughness, ControlledCreatureStatFilter filter, string? grantedKeyword)
        : this(power, toughness, filter, grantedKeyword is null ? [] : [grantedKeyword], excludeOriginal: false) { }

    internal ModifyControlledCreatureStatsEffect(int power, int toughness, ControlledCreatureStatFilter filter,
        IReadOnlyList<string> grantedKeywords, bool excludeOriginal, string? subtypeName = null)
    {
        if (!Enum.IsDefined(filter)) throw new ArgumentOutOfRangeException(nameof(filter));
        Power = power;
        Toughness = toughness;
        Filter = filter;
        GrantedKeywords = Array.AsReadOnly(grantedKeywords.ToArray());
        ExcludeOriginal = excludeOriginal;
        SubtypeName = subtypeName;
    }

    public int Power { get; }
    public int Toughness { get; }
    public ControlledCreatureStatFilter Filter { get; }
    internal IReadOnlyList<string> GrantedKeywords { get; }
    internal bool ExcludeOriginal { get; }
    internal string? SubtypeName { get; }
    internal ModifyControlledCreatureStatsEffect IncludingReturnedSource() => new(Power, Toughness, Filter, GrantedKeywords, false, SubtypeName);
    public override string Id => $"controlled_creature_stats:{Power}:{Toughness}:until_eot"
        + (Filter == ControlledCreatureStatFilter.All ? "" : $":{Filter.ToString().ToLowerInvariant()}")
        + (Filter == ControlledCreatureStatFilter.Subtype ? $":{SubtypeName}" : "")
        + (GrantedKeywords.Count == 0 ? "" : $":{string.Join("+", GrantedKeywords)}")
        + (ExcludeOriginal ? ":other" : "");
    public override string Describe() => (ExcludeOriginal ? "other " : "") + Subject
        + (Power != 0 || Toughness != 0 ? $" get {Power:+#;-#;0}/{Toughness:+#;-#;0}" : "")
        + (GrantedKeywords.Count == 0 ? "" : (Power != 0 || Toughness != 0 ? " and" : "")
            + $" gain {string.Join(" and ", GrantedKeywords)}") + " until end of turn";

    private string Subject => Filter switch {
        ControlledCreatureStatFilter.Flying => "creatures you control with flying",
        ControlledCreatureStatFilter.Samurai => "Samurai creatures you control",
        ControlledCreatureStatFilter.Subtype => $"{SubtypeName}s you control",
        ControlledCreatureStatFilter.WithCounters => "creatures you control with counters on them",
        _ => "creatures you control",
    };

    private bool Matches(MatchState state, CardInstance card) => Filter switch {
        ControlledCreatureStatFilter.Flying => MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying),
        // "Creatures you control with counters on them gain ..." (Bulwark Ox): any counter counts.
        ControlledCreatureStatFilter.WithCounters => card.Counters.Count > 0,
        // Changing changeling is a subtype answer, so this group reads the same live answer as CountSubtypePermanents.
        ControlledCreatureStatFilter.Samurai => CountSubtypePermanents.MatchesSubtype(
            card, state.Cards.GetDefinition(card.Id), "Samurai", state),
        // Live subtype answer (changeling counts), the same one the Samurai filter reads.
        ControlledCreatureStatFilter.Subtype => SubtypeName is { } subtype && CountSubtypePermanents.MatchesSubtype(
            card, state.Cards.GetDefinition(card.Id), subtype, state),
        _ => true,
    };

    public override void Resolve(EffectContext ctx)
    {
        // CR 611.2c: choose the current group once; later entrants/control changes do not retarget it.
        var recipients = ctx.State.Battlefields.Where(card => card.Controller == ctx.Controller
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)
            && (!ExcludeOriginal || card.Id != ctx.Resolution.Source)
            && Matches(ctx.State, card))
            .ToArray();
        var source = ctx.Resolution.Source.IsValid ? ctx.Resolution.Source.ToString() : "effect";
        foreach (var creature in recipients)
        {
            if (Power != 0)
                ctx.Runtime.AddCounterModifier(creature.Id, new StatModifier("power", Power, source, ctx.State.TurnNumber));
            if (Toughness != 0)
                ctx.Runtime.AddCounterModifier(creature.Id, new StatModifier("toughness", Toughness, source, ctx.State.TurnNumber));
            foreach (var keyword in GrantedKeywords)
                GrantKeywordUntilEndOfTurnEffect.TryGrant(creature, keyword, ctx.State.TurnNumber);
        }
        // No printing identity is needed, including when a modeled concealed creature receives the boost.
        var effect = Power == 0 && Toughness == 0 ? "keyword grant" : "stat modifier";
        ctx.Log($"Applied a temporary creature-group {effect} to {recipients.Length} permanent(s).");
    }
}
