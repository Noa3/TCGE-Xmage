// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The untap symbol {Q} in an activation cost (CR 107.6): untap this permanent. It can be paid only while the permanent is tapped,
/// and a creature's {Q} ability obeys summoning sickness like {T} (CR 302.6). Validated in MagicRules.ValidateActivation and paid in
/// MagicCardPool's cost payment.
/// </summary>
internal sealed record UntapSourceCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "untap this permanent";
}
