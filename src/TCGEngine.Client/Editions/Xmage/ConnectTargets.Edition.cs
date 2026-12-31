// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Net;

public static partial class ConnectTargets
{
    /// <summary>This edition hosts no server and joins none of ours: XMage servers are all it offers.</summary>
    static partial void ReplaceTargets(List<ConnectTarget> targets)
    {
        targets.Clear();
        targets.AddRange(EditionTargets());
    }
}
