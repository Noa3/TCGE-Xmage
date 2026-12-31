// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Split second (CR 702.61): as long as a spell with split second is on the stack, players can't cast spells or activate
/// abilities that aren't mana abilities. Triggered abilities still trigger and special actions stay available.
/// </summary>
internal static partial class SplitSecond
{
    [GeneratedRegex(@"\ASplit second(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Contains("Split second", StringComparison.Ordinal) && definition.OracleText.Split('$').Any(IsLine);

    internal static bool Active(MatchState state) =>
        state.Stack.Any(entry => entry.Kind == StackItemKind.Spell && !entry.Countered && entry.SourceCard.IsValid
            && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } && Has(state.Cards.GetDefinition(entry.SourceCard)));
}

public sealed partial class MagicRules
{
    private ActionResult? SplitSecondError(MatchState state, GameAction action)
    {
        if (action is not (PlayCardAction or ActivateAbilityAction) || !SplitSecond.Active(state)) return null;
        if (action is PlayCardAction play && state.Cards.TryGet(play.Card) is not null && IsLand(state.Cards.GetDefinition(play.Card))) return null;
        if (action is ActivateAbilityAction activate && state.Cards.TryGet(activate.Card) is { } card)
        {
            if (card.IsFaceDown && Morph.IsUnmorphId(activate.AbilityId)) return null;
            if (card.Zone.Kind == ZoneKind.Battlefield && !card.IsFaceDown
                && GetCurrentActivatedAbilities(state, card).FirstOrDefault(ability => ability.Id == activate.AbilityId) is { IsManaAbility: true })
                return null;
        }
        return ActionResult.Rejected("A spell with split second is on the stack (CR 702.61a).");
    }
}
