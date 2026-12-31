// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The combined spell-or-permanent target shape (Commit's nonland form and the
/// Deathlace cycle's any-permanent form): one object from either channel, never both.</summary>
public interface ISpellOrPermanentTarget : ITargetSpec
{
    bool IsLegalTarget(MatchState state, CardInstanceId id, PlayerId chooser);
    IReadOnlyList<StackItemId> GetLegalStackTargets(MatchState state, PlayerId chooser);
}

/// <summary>"Target spell or nonland permanent" (Commit): one object chosen from either the stack
/// (a spell) or the battlefield (a nonland permanent), never both. Face-down concealed permanents
/// carry no current types and are not offered.</summary>
public sealed class SpellOrNonlandPermanentTargetSpec : ISpellOrPermanentTarget
{
    public string Describe() => "target spell or nonland permanent";

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        state.Battlefields.Where(card => IsLegalTarget(state, card.Id, chooser)).Select(card => card.Id).ToArray();

    public bool IsLegalTarget(MatchState state, CardInstanceId id, PlayerId chooser) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(state, id))
        && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land);

    public IReadOnlyList<StackItemId> GetLegalStackTargets(MatchState state, PlayerId chooser) =>
        state.Stack.Where(entry => entry.Kind == StackItemKind.Spell && !entry.Countered).Select(entry => entry.Id).ToArray();
}
