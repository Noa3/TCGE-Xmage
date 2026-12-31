// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Suspect" (CR 702.164): a suspected creature can't block and must attack if able. The status
/// is a tag on the creature instance (zone changes reset tags, so a creature that leaves and
/// returns is a new, unsuspected object), mirroring goad's storage in Goad.cs. As with goad,
/// the can't-block half is enforced; the must-attack half is not — the same documented
/// limitation (Goad.AngriffszwangDurchgesetzt), stated here rather than implied.
/// </summary>
public static class Suspect
{
    internal const string Tag = "magic.suspected";

    public static bool IsSuspected(CardInstance creature) => creature.Tags.Contains(Tag);

    public static void SuspectIt(CardInstance creature) => creature.Tags.Add(Tag);

    public static void UnsuspectIt(CardInstance creature) => creature.Tags.Remove(Tag);

    /// <summary>Whether the engine enforces the must-attack-if-able half of suspect. It does not,
    /// exactly as with goad (see Goad.AngriffszwangDurchgesetzt).</summary>
    public const bool AngriffszwangDurchgesetzt = false;

    public static string Describe() =>
        "is suspected (can't block; must attack if able is not enforced)";
}

/// <summary>
/// "Whenever one or more suspected creatures you control attack, ..." (Clandestine Meddler):
/// once per combat in which at least one of the controller's attackers is suspected, collected
/// with every declared attacker like Battalion's.
/// </summary>
internal static class SuspectedAttackersTrigger
{
    private const string Head = "Whenever one or more suspected creatures you control attack, ";

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (!text.StartsWith(Head, StringComparison.Ordinal)) return null;
        var body = text[Head.Length..];
        if (ExactTriggerBody.Read(body, card.Name) is not { Count: > 0 } effects
            || ExactTriggerBody.HasUnanswerableScry(effects)) return null;
        return new TriggeredAbility(id, Head.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], effects, text,
            [new SuspectedAttackersCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [SuspectedAttackersCondition] }
        && ability.Text.StartsWith(Head, StringComparison.Ordinal)
        && ExactTriggerBody.Matches(ability.Text[Head.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
        && definition.OracleText.Split('$').Any(field => AbilityWords.Strip(field.Trim()) == ability.Text);
}

/// <summary>At least one attacker is the trigger controller's suspected creature.</summary>
internal sealed class SuspectedAttackersCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "one or more suspected creatures you control attacked";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Any(id => context.State.Cards.TryGet(id) is { } card
            && card.Controller == context.Controller && Suspect.IsSuspected(card));
}

/// <summary>
/// Absolving Lammasu's own-death trigger: "When ~ dies, you gain 3 life and suspect up to one
/// target creature your opponent controls." The generic own-death paths read untargeted bodies
/// or single-target bodies, not this compound; this reader owns the exact sentence.
/// </summary>
internal static partial class SuspectDeathTrigger
{
    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhen (?<who>.+?) dies, you gain (?<n>\d+) life and suspect up to one target creature your opponent controls\.\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex Body();

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        if (Body().Match(text.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != card.Name && who != "this creature"
            && !(card.Name.Contains(',') && who == card.Name[..card.Name.IndexOf(',')])) return null;
        if (!int.TryParse(match.Groups["n"].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var gain) || gain <= 0) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", $"When {who} dies", TriggerType.OnDestroyed,
            [], [new EntryPermanentTargetSpec("creature your opponent controls").AsUpToOne()],
            [new ChangeLifeEffect(gain), new SuspectTargetEffect()], text.Trim(), [new DiesAsItselfCondition()]);
    }
}

/// <summary>"If ~ is suspected, put a +1/+1 counter on it. Otherwise, suspect it."
/// (Repeat Offender's activation): the branch is judged on the source's tag at resolution.</summary>
internal sealed class SuspectedOrSuspectEffect : EffectComponent
{
    public override string Id => "suspected-or-suspect";
    public override string Describe() => "if this creature is suspected, put a +1/+1 counter on it; otherwise, suspect it";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        if (Suspect.IsSuspected(source))
        {
            context.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, 1);
            context.Log($"{MagicCardNames.Name(context, source)} gets a +1/+1 counter.");
        }
        else
        {
            Suspect.SuspectIt(source);
            context.Log($"{MagicCardNames.Name(context, source)} becomes suspected.");
        }
    }
}

/// <summary>"If it's suspected, exile it. Otherwise, suspect it." (Agrus Kos): judged on the
/// target's suspect tag at resolution.</summary>
internal sealed class SuspectOrExileTargetEffect : EffectComponent
{
    public override string Id => "suspect-or-exile-target";
    public override string Describe() => "if it's suspected, exile it; otherwise, suspect it";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (Suspect.IsSuspected(target))
        {
            context.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Exile, target.Owner));
            context.Log($"{MagicCardNames.Name(context, target)} is exiled.");
        }
        else
        {
            Suspect.SuspectIt(target);
            context.Log($"{MagicCardNames.Name(context, target)} becomes suspected.");
        }
    }
}

/// <summary>
/// "you may suspect one of the other creatures. If you do, ~ is no longer suspected."
/// (Frantic Scapegoat): the arriving creature (the event object) may become suspected instead
/// of the source; choosing it unsuspects the source (the follow-up).
/// </summary>
internal sealed class SuspectEnteringCreatureEffect : ResolutionChoiceEffect
{
    public override string Id => "suspect-entering-creature";
    public override string Describe() => "you may suspect one of the other creatures";

    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Suspect the entering creature?";

    private CardInstanceId? Arrival(AbilityResolution resolution) => resolution.EventController?.Object;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        Arrival(resolution) is { } arrival && arrival != resolution.Source
        && state.Cards.TryGet(arrival) is { Zone.Kind: ZoneKind.Battlefield } card
        && card.Controller == chooser && MagicRules.HasCurrentType(state, arrival, MagicCardTypes.Creature)
            ? [
                new DecisionOption($"suspect:{arrival.Value}", state.Cards.GetDefinition(arrival).Name, arrival),
                new DecisionOption(DecisionOptions.Decline, "Don't suspect it"),
            ]
            : [];

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0 || !selected[0].StartsWith("suspect:", StringComparison.Ordinal)) return;
        var arrival = new CardInstanceId(CardOf(selected[0]).Value);
        if (state.Cards.TryGet(arrival) is { Zone.Kind: ZoneKind.Battlefield } card)
        {
            Suspect.SuspectIt(card);
            runtime.Log($"{MagicCardNames.Name(state, card)} becomes suspected.");
        }
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count > 0 && selected[0].StartsWith("suspect:", StringComparison.Ordinal)
            ? [new UnsuspectSourceEffect()] : [];

    /// <summary>The compound group-entry body: gate + this choice, or null.</summary>
    internal static IReadOnlyList<IEffect>? TryRead(string body, string cardName)
    {
        var match = System.Text.RegularExpressions.Regex.Match(body.Trim(),
            @"\Aif (?<who>.+?) is suspected, you may suspect one of the other creatures\. If you do, (?<who2>.+?) is no longer suspected\.\z",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!match.Success) return null;
        static bool IsNamed(string who, string cardName) =>
            who == cardName || who == "this creature"
            || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')];
        if (!IsNamed(match.Groups["who"].Value, cardName) || !IsNamed(match.Groups["who2"].Value, cardName)) return null;
        return InterveningIfGate.Read($"{match.Groups["who"].Value} is suspected", cardName) is { } gate
            ? [gate, new SuspectEnteringCreatureEffect()] : null;
    }
}

/// <summary>"~ is no longer suspected": the resolving source stops being suspected.</summary>
internal sealed class UnsuspectSourceEffect : EffectComponent
{
    public override string Id => "unsuspect-source";
    public override string Describe() => "this creature is no longer suspected";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { } source && Suspect.IsSuspected(source))
        {
            Suspect.UnsuspectIt(source);
            context.Log($"{MagicCardNames.Name(context, source)} is no longer suspected.");
        }
    }
}

/// <summary>"suspect it": the resolving source itself becomes suspected.</summary>
internal sealed class SuspectSelfEffect : EffectComponent
{
    public override string Id => "suspect-self";
    public override string Describe() => "suspect this creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
        {
            Suspect.SuspectIt(source);
            context.Log($"{MagicCardNames.Name(context, source)} becomes suspected.");
        }
    }
}

/// <summary>"Suspect it." after the target was affected (Caught Red-Handed; It Doesn't Add
/// Up's returned card): the first target becomes suspected if it is on the battlefield now.</summary>
internal sealed class SuspectTargetEffect : EffectComponent
{
    public override string Id => "suspect-target";
    public override string Describe() => "suspect it";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        Suspect.SuspectIt(target);
        context.Log($"{MagicCardNames.Name(context, target)} becomes suspected.");
    }
}

/// <summary>"all suspected creatures are no longer suspected" (Absolving Lammasu's ETB):
/// every suspected creature on the battlefield stops being suspected.</summary>
internal sealed class UnsuspectAllEffect : EffectComponent
{
    public override string Id => "unsuspect-all";
    public override string Describe() => "all suspected creatures are no longer suspected";

    public override void Resolve(EffectContext context)
    {
        var count = 0;
        foreach (var card in context.State.Battlefields)
        {
            if (!Suspect.IsSuspected(card)) continue;
            Suspect.UnsuspectIt(card);
            count++;
        }
        if (count > 0) context.Log($"All suspected creatures are no longer suspected ({count}).");
    }
}

/// <summary>"suspect enchanted creature": the Aura's host becomes suspected.</summary>
internal sealed class SuspectEnchantedEffect : EffectComponent
{
    public override string Id => "suspect-enchanted";
    public override string Describe() => "suspect enchanted creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { AttachedTo: { } host }
            && context.State.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield } enchanted)
        {
            Suspect.SuspectIt(enchanted);
            context.Log($"{MagicCardNames.Name(context, enchanted)} becomes suspected.");
        }
    }
}
