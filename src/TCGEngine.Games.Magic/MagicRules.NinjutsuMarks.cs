// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A ninjutsu ability's marks on its card (second review, N8): the zone commander ninjutsu was activated from
/// (<see cref="NinjutsuEffect.ActivatedFromPrefix"/>) and the attack target of the returned creature
/// (<see cref="MagicRules.EntryAttackTargetPrefix"/> with the activation's key). <see cref="NinjutsuEffect"/> takes them as
/// it resolves; an ability that leaves the stack without resolving - countered, or removed - leaves them behind, so they are
/// retired here as soon as no stack object of that resolution is left.
/// </summary>
public sealed partial class MagicRules
{
    private static readonly string NinjutsuAttackPrefix = EntryAttackTargetPrefix + "ninjutsu:";

    /// <summary>State-based hook: drops the marks of ninjutsu activations whose ability is no longer on the stack.</summary>
    private static void RetireUnresolvedNinjutsuMarks(MatchState state)
    {
        HashSet<long>? waiting = null;
        foreach (var card in state.Cards.All())
        {
            if (card.Tags.Count == 0) continue;
            List<string>? stale = null;
            foreach (var tag in card.Tags)
                if (NinjutsuResolutionOf(tag) is { } resolution
                    && !(waiting ??= state.Stack.Select(entry => entry.Resolution.Id.Value).ToHashSet()).Contains(resolution))
                    (stale ??= []).Add(tag);
            if (stale is not null)
                foreach (var tag in stale) card.Tags.Remove(tag);
        }
    }

    /// <summary>The resolution a ninjutsu mark belongs to, or null for every other tag.</summary>
    private static long? NinjutsuResolutionOf(string tag)
    {
        var rest = tag.StartsWith(NinjutsuEffect.ActivatedFromPrefix, StringComparison.Ordinal) ? tag[NinjutsuEffect.ActivatedFromPrefix.Length..]
            : tag.StartsWith(NinjutsuAttackPrefix, StringComparison.Ordinal) ? tag[NinjutsuAttackPrefix.Length..]
            : null;
        if (rest is null) return null;
        var colon = rest.IndexOf(':');
        return colon > 0 && long.TryParse(rest[..colon], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) ? resolution : null;
    }
}
