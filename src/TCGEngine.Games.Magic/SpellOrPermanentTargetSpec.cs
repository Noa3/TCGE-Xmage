// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Target spell or permanent" (Deathlace cycle): one object chosen from either
/// the stack (a spell) or the battlefield (any permanent, lands included), never both.</summary>
public sealed class SpellOrPermanentTargetSpec : ISpellOrPermanentTarget
{
    public string Describe() => "target spell or permanent";

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        state.Battlefields.Where(card => IsLegalTarget(state, card.Id, chooser)).Select(card => card.Id).ToArray();

    public bool IsLegalTarget(MatchState state, CardInstanceId id, PlayerId chooser) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(state, id));

    public IReadOnlyList<StackItemId> GetLegalStackTargets(MatchState state, PlayerId chooser) =>
        state.Stack.Where(entry => entry.Kind == StackItemKind.Spell && !entry.Countered).Select(entry => entry.Id).ToArray();
}
