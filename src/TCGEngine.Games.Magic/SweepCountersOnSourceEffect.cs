// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "destroy all artifacts and enchantments. Put a +1/+1 counter on ~ for each permanent destroyed this way." (Bane of
/// Progress's entry body): one simultaneous destruction of every permanent of the listed types (CR 701.7), then as many
/// +1/+1 counters on the source as permanents actually left the battlefield that way (a regenerated or indestructible one
/// is not destroyed, CR 701.19c, 702.12b). The counters need the source still on the battlefield.
/// </summary>
internal sealed partial class SweepCountersOnSourceEffect(IReadOnlyList<string> types) : EffectComponent
{
    [GeneratedRegex(@"\A[Dd]estroy all (?<types>(?:artifacts|creatures|enchantments|lands|planeswalkers)(?:(?:, | and |, and )(?:artifacts|creatures|enchantments|lands|planeswalkers))*)\. Put an? \+1/\+1 counter on (?<who>.+?) for each permanent destroyed this way\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    internal IReadOnlyList<string> Types { get; } = types;
    public override string Id => "sweep-counters-on-source:" + string.Join("+", Types);
    public override string Describe() => $"destroy all {string.Join(" and ", Types.Select(t => t.ToLowerInvariant() + "s"))}; put a +1/+1 counter on this for each permanent destroyed this way";

    internal static IReadOnlyList<IEffect>? Read(string body, string cardName)
    {
        if (Body().Match(body.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        var shortName = cardName.Contains(',') ? cardName[..cardName.IndexOf(',')] : cardName;
        if (who != cardName && who != shortName && who is not ("~" or "this creature" or "it")) return null;
        var types = match.Groups["types"].Value.Replace(", and ", ",", StringComparison.Ordinal).Replace(" and ", ",", StringComparison.Ordinal)
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word switch
            {
                "artifacts" => MagicCardTypes.Artifact, "creatures" => MagicCardTypes.Creature, "enchantments" => MagicCardTypes.Enchantment,
                "lands" => MagicCardTypes.Land, _ => MagicCardTypes.Planeswalker,
            }).Distinct().ToArray();
        return [new SweepCountersOnSourceEffect(types)];
    }

    public override void Resolve(EffectContext context)
    {
        var victims = context.State.Battlefields
            .Where(card => Types.Any(type => MagicRules.HasCurrentType(context.State, card.Id, type)))
            .Select(card => card.Id).ToArray();
        if (victims.Length > 0) context.Runtime.DestroyPermanentsTogether(victims, Describe());
        var destroyed = victims.Count(id => context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield });
        context.Log($"{destroyed} permanent(s) destroyed.");
        if (destroyed > 0 && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            context.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, destroyed);
    }
}
