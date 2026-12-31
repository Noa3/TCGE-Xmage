// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Activated-ability bodies of the Elf decks, each a sentence other cards print the same way:
/// "Target 1/1 creature gets +1/+2 until end of turn." (Pendelhaven; the target's current power and toughness, CR 208.1),
/// "Put a +1/+1 counter on target creature for each Elf you control." (Immaculate Magistrate; counted on resolution,
/// CR 608.2h), "Elves you control get +2/+2 and gain deathtouch until end of turn." / "Elf creatures you control get +3/+3
/// and gain trample until end of turn." (Elvish Warmaster, Ezuri; CR 611.2c fixes the affected set on resolution) and
/// "Regenerate another target Elf." (Ezuri; CR 701.19a, the source itself is not a legal target).
/// </summary>
internal static partial class ExactActivationBody
{
    [GeneratedRegex(@"\ATarget (?<p>\d+)/(?<t>\d+) creature gets (?<dp>[+-]\d+)/(?<dt>[+-]\d+) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SizedTargetPump();

    [GeneratedRegex(@"\APut a \+1/\+1 counter on target creature for each (?<what>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CountedTargetCounters();

    [GeneratedRegex(@"\A(?:(?<type>[A-Z][a-z]+) creatures|(?<plural>[A-Z][a-z]+)) you control get (?<p>[+-]\d+)/(?<t>[+-]\d+) and gain (?<kw>deathtouch|trample|first strike|lifelink|vigilance|haste|flying|reach|menace|indestructible) until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SubtypeTeamPumpGains();

    [GeneratedRegex(@"\ARegenerate another target (?<type>[A-Z][a-z]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex RegenerateAnotherOfType();

    private static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadTribalActivation(string name, string body)
    {
        var text = body.Trim();
        if (SizedTargetPump().Match(text) is { Success: true } sized
            && int.TryParse(sized.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var size)
            && int.TryParse(sized.Groups["t"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var sizeT)
            && int.TryParse(sized.Groups["dp"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var dp)
            && int.TryParse(sized.Groups["dt"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var dt)
            && (dp != 0 || dt != 0))
            return ([new TargetSpec($"target {size}/{sizeT} creature", (state, id) =>
                    state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                    && MagicRules.PowerOf(state, card) == size && MagicRules.ToughnessOf(state, card) == sizeT)],
                [new ModifyStatsEffect(dp, dt, "until end of turn")]);
        if (CountedTargetCounters().Match(text) is { Success: true } counters
            && ForEachCount.Read(counters.Groups["what"].Value, name) is { } count)
            return ([MagicTargets.Creature], [new CountedTargetCountersEffect(MagicCounters.PlusOnePlusOne, counters.Groups["what"].Value, count)]);
        if (SubtypeTeamPumpGains().Match(text) is { Success: true } team
            && (team.Groups["type"].Success ? team.Groups["type"].Value
                : ForEachCount.SingularSubject(team.Groups["plural"].Value + " you control") is { } singular && singular.EndsWith(" you control", StringComparison.Ordinal)
                    ? singular[..^" you control".Length] : null) is { } type
            && CreatureTypes.All.Any(known => known == type)
            && int.TryParse(team.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power)
            && int.TryParse(team.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var toughness))
            return ([], [new ModifyControlledCreatureStatsEffect(power, toughness, ControlledCreatureStatFilter.Subtype, [team.Groups["kw"].Value], false, type)]);
        if (RegenerateAnotherOfType().Match(text) is { Success: true } regenerate && CreatureTypes.All.Any(known => known == regenerate.Groups["type"].Value))
            return ([new EntryPermanentTargetSpec(regenerate.Groups["type"].Value).AsAnother()], [new RegenerateTargetEffect()]);
        return null;
    }
}

/// <summary>"Put a +1/+1 counter on target creature for each Elf you control.": the count is taken as it resolves.</summary>
internal sealed class CountedTargetCountersEffect(string counterType, string counted, ForEachCount.Count count) : EffectComponent
{
    internal string CounterType { get; } = counterType;
    internal string Counted { get; } = counted;
    public override string Id => $"magic:counted-target-counters:{CounterType}:{Counted}";
    public override string Describe() => $"put a {CounterType} counter on target creature for each {Counted}";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
            || context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return;
        var times = count(context.State, source);
        if (times <= 0) return;
        context.Runtime.AddCounter(target.Id, CounterType, times);
        context.Log(FormattableString.Invariant($"Put {times} {CounterType} counter(s) on {MagicCardNames.Name(context, target)}."));
    }
}
