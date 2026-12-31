// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Core;

public static partial class DeckList
{
    public sealed partial record Parsed
    {
        /// <summary>The commander the <c>COMMANDER:</c> header names: <see cref="Leader"/>.</summary>
        public string? Commander => Leader;

        /// <summary>The finish a mark on the <c>COMMANDER:</c> header asks for: <see cref="LeaderFinish"/>.</summary>
        public string CommanderFinish { get => LeaderFinish; init => LeaderFinish = value; }
    }
}
