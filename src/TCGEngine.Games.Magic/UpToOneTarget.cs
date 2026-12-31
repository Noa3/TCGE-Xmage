// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.CompilerServices;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "up to one target &lt;card&gt;" for a single card target that is not a permanent spec (a card in a graveyard): the same
/// target slot, which may also be left empty (CR 601.2c, 115.1). The slot keeps its printed description; the mark rides on
/// the spec instance, the way <see cref="MultiTargetGroup"/> marks its slots.
/// </summary>
internal static class UpToOneTarget
{
    private static readonly ConditionalWeakTable<ITargetSpec, object> Marked = new();

    internal static TargetSpec Mark(TargetSpec single)
    {
        var copy = new TargetSpec(single.Describe(), (state, chooser, id) => single.IsLegalTarget(state, id, chooser));
        Marked.AddOrUpdate(copy, new object());
        return copy;
    }

    internal static bool Is(ITargetSpec spec) => Marked.TryGetValue(spec, out _);

    /// <summary>Whether this target list is one slot that may be left empty.</summary>
    internal static bool AllowsNone(IReadOnlyList<ITargetSpec> specs) =>
        specs is [EntryPermanentTargetSpec { UpToOne: true }] || specs is [var only] && Is(only);
}
