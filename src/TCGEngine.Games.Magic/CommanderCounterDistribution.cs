// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Stumpsquall Hydra enters the battlefield, distribute X +1/+1 counters among it and any number of commanders." X is the
/// value announced as the creature spell was cast (CR 107.3m): MagicRules records it on the permanent as the spell resolves onto
/// the battlefield (<see cref="CastX"/>), and a later entry from anywhere else clears it, so a returned Hydra has X = 0. The
/// counters are divided as the ability resolves (no target, CR 608.2d): one question per counter among the source (while on the
/// battlefield) and every commander on the battlefield, any player's; with a single recipient all counters go to it at once.
/// </summary>
internal static class CastX
{
    internal const string Prefix = "magic.cast-x:";

    internal static string Tag(int x) => Prefix + x.ToString(CultureInfo.InvariantCulture);

    internal static int Of(CardInstance card) => card.Tags.FirstOrDefault(tag => tag.StartsWith(Prefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[Prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var x) ? x : 0;

    internal static void Clear(CardInstance card) => card.Tags.RemoveWhere(tag => tag.StartsWith(Prefix, StringComparison.Ordinal));
}

internal sealed class DistributeCastXAmongCommandersEffect : ResolutionChoiceEffect
{
    internal const string Text = "distribute X +1/+1 counters among it and any number of commanders";
    private const string OptionPrefix = "distribute:";

    public override string Id => "distribute-cast-x-among-it-and-commanders";
    public override string Describe() => Text;

    internal override string Prompt(MatchState state, PlayerId controller) => "Put a +1/+1 counter on it or on a commander.";

    internal override bool AutoSingle => true;

    // The counters still to place ride on the source as its CastX, counted down by each answer, so the options recomputed for
    // an answer are the ones that were asked.
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is not { } hydra || CastX.Of(hydra) <= 0) return [];
        var recipients = state.Battlefields
            .Where(card => card.Id == source || card.Tags.Contains(CommanderRules.CommanderTag))
            .OrderBy(card => card.Id == source ? 0 : 1).ThenBy(card => card.Id.Value).ToArray();
        var all = recipients.Length == 1;
        return recipients.Select(card => new DecisionOption(
            FormattableString.Invariant($"{OptionPrefix}{source.Value}:{card.Id.Value}{(all ? ":all" : "")}"),
            state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();
    }

    private static (CardInstanceId Source, CardInstanceId Recipient, bool All)? Parse(string option)
    {
        if (!option.StartsWith(OptionPrefix, StringComparison.Ordinal)) return null;
        var parts = option[OptionPrefix.Length..].Split(':');
        if (parts.Length is not (2 or 3) || parts.Length == 3 && parts[2] != "all") return null;
        return long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var source)
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var card)
            ? (new CardInstanceId(source), new CardInstanceId(card), parts.Length == 3) : null;
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || Parse(chosen) is not var (sourceId, recipient, all) || state.Cards.TryGet(sourceId) is not { } source) return;
        var left = CastX.Of(source);
        if (left <= 0) return;
        var placed = all ? left : 1;
        CastX.Clear(source);
        if (left - placed > 0) source.Tags.Add(CastX.Tag(left - placed));
        if (state.Cards.TryGet(recipient) is { Zone.Kind: ZoneKind.Battlefield })
            runtime.AddCounter(recipient, MagicCounters.PlusOnePlusOne, placed);
    }

    // The next counter is asked by the same instruction; it has no options once the count reaches zero.
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var chosen] && Parse(chosen) is var (_, _, all) && !all ? [new DistributeCastXAmongCommandersEffect()] : [];
}
