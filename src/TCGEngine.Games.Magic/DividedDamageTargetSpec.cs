// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The one-or-two-recipient target domain of the bounded two-damage program.</summary>
public sealed class DividedDamageTargetSpec : ITargetSpec
{
    private static readonly DamageTargetSpec Damage = new();
    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) => Damage.GetLegalTargets(state, chooser);
    public IReadOnlyList<PlayerId> GetLegalPlayerTargets(MatchState state, PlayerId chooser) => Damage.GetLegalPlayerTargets(state, chooser);
    public bool IsLegalPermanentTarget(MatchState state, CardInstanceId target, PlayerId chooser) => Damage.IsLegalPermanentTarget(state, target, chooser);
    public string Describe() => "one or two damage targets";
}
