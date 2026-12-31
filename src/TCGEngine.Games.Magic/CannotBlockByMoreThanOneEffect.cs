// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Stalking Tiger can't be blocked by more than one creature." — a printed ceiling on how many of
/// the defender's creatures may answer this card at the same time.
/// </summary>
/// <remarks>
/// <para>
/// <b>A marker, not a resolving effect</b>, exactly like <see cref="CannotBlockEffect"/>: the
/// blocking rules read the same sentence off the definition, so a card that prints the ceiling among
/// other abilities is judged the same way as a card whose whole text is the ceiling. Resolving it
/// does nothing.
/// </para>
/// <para>
/// It carries the ceiling rather than being a bare flag because "more than one" is the only form read
/// today, and a flag would have to be replaced the moment a second quantity is ever read.
/// </para>
/// </remarks>
public sealed class CannotBlockByMoreThanOneEffect : EffectComponent
{
    public CannotBlockByMoreThanOneEffect(int maxBlockers) => MaxBlockers = maxBlockers;

    /// <summary>How many creatures may block this card at the same time.</summary>
    public int MaxBlockers { get; }

    public override string Id => $"cannot-be-blocked-by-more-than-{MaxBlockers}";

    public override string Describe() => MaxBlockers == 1
        ? "can't be blocked by more than one creature"
        : $"can be blocked by at most {MaxBlockers} creatures";

    public override void Resolve(EffectContext ctx) { }
}
