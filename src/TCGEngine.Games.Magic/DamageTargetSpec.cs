// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One damage target: a legal physical permanent OR a living player, never both.</summary>
public sealed class DamageTargetSpec : ITargetSpec
{
    private static readonly PlayerTargetSpec Players = new();

    public DamageTargetSpec() : this(false) { }

    public DamageTargetSpec(bool creaturesOnly) => CreaturesOnly = creaturesOnly;

    /// <summary>Bounded recipes can refuse unsupported loyalty/defense handling without changing existing callers.</summary>
    public bool CreaturesOnly { get; }
    internal bool PlaneswalkersOnly { get; init; }

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        CreaturesOnly || PlaneswalkersOnly
            ? MagicTargets.DamageablePermanent.GetLegalTargets(state, chooser).Where(id => IsLegalPermanentTarget(state, id, chooser)).ToArray()
            : MagicTargets.DamageablePermanent.GetLegalTargets(state, chooser);

    public bool IsLegalPermanentTarget(MatchState state, CardInstanceId id, PlayerId chooser)
    {
        if (!MagicTargets.DamageablePermanent.IsLegalTarget(state, id, chooser)) return false;
        if (PlaneswalkersOnly) return MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker);
        if (!CreaturesOnly || state.Cards.Get(id).IsFaceDown) return true;
        var definition = state.Cards.GetDefinition(id);
        // A creature planeswalker/battle still needs its additional damage consequence implemented.
        return MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
            && !definition.HasType(MagicCardTypes.Planeswalker) && !definition.HasType(MagicCardTypes.Battle);
    }

    public IReadOnlyList<PlayerId> GetLegalPlayerTargets(MatchState state, PlayerId chooser) =>
        Players.GetLegalPlayerTargets(state, chooser);

    public string Describe() => PlaneswalkersOnly ? "target player or planeswalker" : "any target";
}
