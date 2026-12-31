// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Domain — Tribal Flames deals X damage to any target, where X is the number
/// of basic land types among lands you control." (Tribal Flames): the domain
/// count from ForEachCount, carried as a dynamic amount on the ordinary
/// any-target damage effect. The parallel counted reader cannot take shape
/// here because the ability word ("Domain - ") precedes the card name the
/// generic sentence reader keys on.
/// </summary>
internal static class TribalFlamesRecipe
{
    internal const string Text =
        "Domain - Tribal Flames deals X damage to any target, where X is the number of basic land types among lands you control.";
    internal const string ShortText =
        "Tribal Flames deals X damage to any target, where X is the number of basic land types among lands you control.";
}

internal sealed record DomainDamageAmount : IDynamicValue
{
    private static readonly ForEachCount.Count Domain =
        ForEachCount.Read("basic land type among lands you control", "Tribal Flames")
        ?? throw new InvalidOperationException("The domain count is unreadable.");

    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Cards.TryGet(resolution.Source) is { } source ? Domain(state, source) : 0;

    public string Describe() => "the number of basic land types among lands you control";
}
