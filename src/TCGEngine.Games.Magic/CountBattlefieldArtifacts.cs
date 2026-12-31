// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts current modeled battlefield artifacts, excluding concealed printed types.</summary>
public sealed record CountBattlefieldArtifacts : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(card => !card.IsFaceDown && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Artifact));

    public string Describe() => "the number of artifacts on the battlefield";
}
