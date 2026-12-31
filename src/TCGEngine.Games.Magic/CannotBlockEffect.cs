// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Hulking Cyclops can't block." — a printed, unconditional restriction on the card itself.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a marker, not a resolving effect.</b> The restriction is read off the card's text and
/// consulted by the blocking rules (<c>MagicRules.CanBlock</c>), so offers and manual blocker
/// declarations ask the same question. Resolving it does nothing.
/// </para>
/// <para>
/// It must stay narrow: "can't block creatures with power 2 or less", "can't block this turn",
/// aura-host restrictions and unleash's conditional reminder are different sentences and stay
/// unread. Reading them as this marker would silently lift a condition the card prints.
/// </para>
/// </remarks>
public sealed class CannotBlockEffect : EffectComponent
{
    public override string Id => "cannot-block";

    public override string Describe() => "can't block";

    public override void Resolve(EffectContext ctx) { }
}
