// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Core;

/// <summary>Magic's names for the leader rules of <see cref="DeckBuildRules"/>: the commander of CR 903.</summary>
public sealed partial record DeckBuildRules
{
    /// <summary>The most copies of the commander: <see cref="LeaderMaxCopies"/>.</summary>
    public int? CommanderMaxCopies { get => LeaderMaxCopies; init => LeaderMaxCopies = value; }

    /// <summary>Whether this format has a commander: <see cref="SupportsLeader"/>.</summary>
    public bool SupportsCommander { get => SupportsLeader; init => SupportsLeader = value; }

    /// <summary>Whether a commander is allowed: <see cref="HasLeaderRules"/>.</summary>
    public bool HasCommanderRules => HasLeaderRules;
}
