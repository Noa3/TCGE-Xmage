// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

/// <summary>Magic's name for the leader of an uploaded deck: its commander (CR 903).</summary>
public sealed partial record ParsedDeckUpload
{
    /// <summary>The resolved definition id of the deck's commander: <see cref="Leader"/>.</summary>
    public string? Commander => Leader;
}
