// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // Only processed DealDamageToPlayer results enter the source-free presentation feed.
    public bool SupportsPlayerDamagePresentation => true;
}
