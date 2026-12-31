// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

// Ported from magefree/mage (MIT, Copyright (c) 2010 betasteward@gmail.com), pinned at
// master = 4ba05286cecc7c3a2bfc7c977f5c07854e172be5:
//   Mage/src/main/java/mage/constants/TargetController.java
// See docs/XMAGE_PORT.md.

/// <summary>
/// Whose card a filter is talking about, which is not the same question as "whose card is it".
/// </summary>
/// <remarks>
/// <para>
/// xmage has one enum for this and it is used by nearly every filter: <c>FilterControlledPermanent</c>
/// is <c>add(TargetController.YOU.getControllerPredicate())</c> and nothing else. Fourteen values,
/// and the two that matter most are the ones a two-player engine gets wrong by accident.
/// </para>
/// <para>
/// <b>Owner and controller are different players.</b> You play a card from your opponent's deck
/// (Imp, an effect that does this) and it is <em>theirs</em> while you control it. A filter that
/// conflated the two would let a card that says "creature you control" target a creature that is
/// merely in your control, and refuse one you actually own.
/// </para>
/// <para>
/// <b>Opponent is not "not you".</b> In a two-player game the two are the same set, and code written
/// for two players gets away with it. In a 2v2 the difference is the whole game: an allied creature is
/// controlled by somebody who is not you and is not your opponent either. <c>OPPONENT</c> therefore
/// asks the match, not the controller, and <c>NOT_YOU</c> stays the weaker question that includes
/// allies.
/// </para>
/// </remarks>
public enum TargetController
{
    /// <summary>The card's controller is the player choosing.</summary>
    You = 0,

    /// <summary>The card's controller is somebody other than the player choosing - allies included.</summary>
    NotYou = 1,

    /// <summary>The card's controller is an opponent of the player choosing.</summary>
    Opponent = 2,

    /// <summary>The card's controller is on the choosing player's team, themselves included.</summary>
    Team = 3,

    /// <summary>Whoever holds priority.</summary>
    Active = 4,

    /// <summary>Whoever does not hold priority.</summary>
    Inactive = 5,

    /// <summary>Nobody in particular.</summary>
    Any = 6,

    /// <summary>The controller of the ability this filter belongs to.</summary>
    SourceController = 7,

    /// <summary>The player the source is attached to, for an aura.</summary>
    Enchanted = 8,

    /// <summary>The controller of the monarch, for cards that name it. Commander's card.</summary>
    Monarch = 9,
}

public static class TargetControllerExtensions
{
    /// <summary>
    /// Whether a card's controller satisfies this, for a player who is choosing.
    /// </summary>
    /// <param name="chooser">The player the filter is being evaluated for.</param>
    /// <param name="teams">
    /// The seating, when the match has one. A 2v2 with teams and a free-for-all of four look the same
    /// to this code and different to the rules, and that is the point: the answer comes from the
    /// match rather than from how many seats there are.
    /// </param>
    public static bool IsMet(
        this TargetController controller,
        MatchState state,
        PlayerId chooser,
        PlayerId cardController,
        IReadOnlyList<IReadOnlyList<PlayerId>>? teams = null)
    {
        ArgumentNullException.ThrowIfNull(state);

        return controller switch
        {
            TargetController.Any => true,

            // Control, not ownership: a card played out of an opponent's deck is theirs and yours at
            // the same time, and a filter that asked "do you own this" would answer differently.
            TargetController.You => cardController == chooser,
            TargetController.NotYou => cardController != chooser,

            // The distinction the two-player shortcut loses. An allied permanent is controlled by
            // somebody who is not you, and is not your opponent either.
            TargetController.Opponent =>
                cardController != chooser && state.OpponentsOf(chooser, teams).Any(p => p.Id == cardController),

            TargetController.Team =>
                cardController == chooser || !state.OpponentsOf(chooser, teams).Any(p => p.Id == cardController),

            TargetController.Active => state.IsActivePlayer(cardController),
            TargetController.Inactive => !state.IsActivePlayer(cardController),
            TargetController.SourceController => false,
            TargetController.Enchanted => false,
            TargetController.Monarch => false,

            _ => true,
        };
    }

    /// <summary>
    /// The values a filter can be built from today, as the predicate a filter carries.
    /// </summary>
    /// <remarks>
    /// <c>SOURCE_CONTROLLER</c>, <c>ENCHANTED</c> and <c>MONARCH</c> return false above rather than
    /// throwing, and the reason is worth stating: they are all questions about the *source* of the
    /// ability, not about the card being filtered, and a predicate that has no source cannot answer
    /// them. Returning false refuses the target, which is the safe direction — but it means a card
    /// built on one of these is refused rather than wrongly allowed, and the filter that names one
    /// says so.
    /// </remarks>
    public static bool NeedsTheSource(this TargetController controller) =>
        controller is TargetController.SourceController
            or TargetController.Enchanted
            or TargetController.Monarch;
}
