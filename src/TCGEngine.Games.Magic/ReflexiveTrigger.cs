// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "you may pay {2}. When you do, target creature gets -2/-2 until end of turn." (CR 603.12): when the resolving ability's
/// optional action is performed, a reflexive triggered ability triggers. It is put on the stack the next time a player would
/// receive priority, with its own target chosen then (the generic trigger target question), so players may respond to it.
/// The inner ability is derived from the registered outer ability (id "&lt;outer&gt;:reflexive"), which is how snapshots and the
/// trigger queue find it again.
/// </summary>
internal sealed class ReflexiveTriggerEffect(IReadOnlyList<ITargetSpec> targets, IReadOnlyList<IEffect> effects, string sentence) : EffectComponent
{
    internal const string Tag = "magic.reflexive";
    internal const string Suffix = ":reflexive";

    internal IReadOnlyList<ITargetSpec> Targets { get; } = targets;
    internal IReadOnlyList<IEffect> Effects { get; } = effects;
    /// <summary>The printed reflexive sentence without "When you do, " (its ability text).</summary>
    internal string Sentence { get; } = sentence;

    public override string Id => "reflexive:" + string.Join(";", Targets.Select(spec => spec.GetType().Name + "=" + spec.Describe()))
        + ":" + string.Join("+", Effects.Select(effect => effect.Id));
    public override string Describe() => "when you do, " + string.Join(" and ", Effects.Select(effect => effect.Describe()));

    // The optional action was performed: mark the resolving source; MagicRules turns the mark into the waiting trigger as the
    // outer resolution completes (CollectReflexiveTriggers).
    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { } source)
            source.TurnBound.Add(new TurnBoundEffect(Tag, context.Resolution.Ability.Id, context.State.TurnNumber));
    }

    /// <summary>The reflexive triggered ability of <paramref name="outer"/>.</summary>
    internal TriggeredAbility For(ICardAbility outer) => new(outer.Id + Suffix, "Reflexive trigger", TriggerType.OnEnterBattlefield, [],
        Targets, Effects, "When you do, " + Sentence, needsOnBattlefield: false);

    internal static IEnumerable<ReflexiveTriggerEffect> In(IEnumerable<IEffect> effects) => effects.SelectMany(effect => effect switch
    {
        ReflexiveTriggerEffect reflexive => [reflexive],
        OptionalTriggerEffect optional => In(optional.Inner),
        OptionalPaymentEffect payment => In(payment.Inner),
        SacrificeOwnPermanentEffect sacrifice => In(sacrifice.Then),
        MayDiscardThenEffect discard => In(discard.Then),
        PayEnergyThenEffect energy => In(energy.Inner),
        PayLifeThenEffect life => In(life.Inner),
        _ => Array.Empty<ReflexiveTriggerEffect>(),
    });

    internal static bool IsReflexive(ICardAbility ability) => IsReflexive(ability.Id);
    internal static bool IsReflexive(string id) => id.EndsWith(Suffix, StringComparison.Ordinal);

    /// <summary>The reflexive ability registered through <paramref name="definition"/>'s outer abilities, if this is one.</summary>
    internal static TriggeredAbility? Find(IEnumerable<ICardAbility> abilities, string id, string text)
    {
        if (!id.EndsWith(Suffix, StringComparison.Ordinal)) return null;
        var outerId = id[..^Suffix.Length];
        foreach (var outer in abilities.Where(ability => ability.Id == outerId))
            foreach (var reflexive in In(outer.Effects))
                if (reflexive.For(outer) is { } inner && inner.Text == text) return inner;
        return null;
    }
}
