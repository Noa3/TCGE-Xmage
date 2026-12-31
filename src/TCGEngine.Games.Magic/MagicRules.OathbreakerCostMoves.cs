// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Oathbreaker 906.10 for the moves a player makes as a cost: "If your Oathbreaker would be put into your library, hand,
/// graveyard, or exile from anywhere, you may return it to your command zone instead" - also when it is discarded,
/// sacrificed, returned or exiled to pay for a spell or an ability (CR 601.2h, 602.2b). The costs are chosen inside the
/// submitted action (the cards to discard, exile, sacrifice or return are in its payload) and the action has not run when
/// it is validated, so each Oathbreaker such a payment would move is asked of its owner before the action runs.
/// </summary>
/// <remarks>
/// <para>
/// <b>A held cast or activation.</b> A cast or an activation whose payment in this very call would move a designated
/// Oathbreaker (<see cref="CostMovesOf"/>, mirroring <c>CastCard</c> / <c>PayCastingCardCosts</c> / <c>Convoke.Tap</c> and
/// <c>MagicCardPool.PayAbilityCosts</c>) does not run yet: the Oathbreaker's owner is asked the fix lane's question (the
/// same four sentences and options), one Oathbreaker at a time, and the question's key carries the action exactly as it
/// was submitted (its replay JSON) with the answers given so far. The last answer runs the held action as submitted, and
/// each answer is applied as the replacement at the move itself (<c>ReplaceCommanderMoveDestination</c> and the group
/// hook), bound to the card, its zone-move version and the destination; an answer the payment did not use is dropped in
/// the same call. A snapshot taken while asking holds everything in the pending question; a replay submits the same
/// action and answer and asks the same question again. A question whose action, card or answers no longer match the
/// state is refused and dropped.
/// </para>
/// <para>
/// <b>A cast whose payment waits.</b> A cast without an announced payment whose mana is still due (and a divided-damage
/// spell) is put on the stack and pays its card costs when its payment question is answered: that answer is held like the
/// other held choices (MagicRules.OathbreakerZoneMoves.cs, <see cref="UnpaidSpellCostMoves"/>).
/// </para>
/// <para>
/// <b>A random discard.</b> A cost that discards a card at random (CR 701.9b) picks it first and then discards it; the
/// replacement is chosen when the picked card would move. When the payer's hand holds an Oathbreaker, the pick is drawn
/// from the random source before the activation runs - the one draw <see cref="RandomDiscardCost.Pay"/> would make, at
/// the same point of the random sequence - and the payment uses that very card (<see cref="RandomDiscardCost.Predrawn"/>).
/// </para>
/// <para>
/// <b>Commander (CR 903.9b).</b> The same held action runs in every other Commander-family match (Commander, Commander
/// (2 Teams), Two-Headed Giant Commander, Commander 1v1, Brawl, Commander Draft, Archenemy Commander) for the cost moves
/// CR 903.9b replaces there - a designated commander put into its owner's hand or library (ninjutsu's, commander ninjutsu's,
/// sneak's and web-slinging's returned creature, any other "return ... to its owner's hand" cost) - with the Commander
/// question; the owner is asked also when another player controls the commander. A graveyard or exile move keeps CR 903.9a's
/// state-based question there, so a random discard is never drawn early outside Oathbreaker.
/// </para>
/// <para>Oathbreaker and the Commander-family formats run this; a duel or any other match pays its costs exactly as before.</para>
/// </remarks>
public sealed partial class MagicRules
{
    private const string OathbreakerHeldActionPrefix = "magic.oathbreaker.held-action:";

    /// <summary>The resolution an answer of a held cast or activation is bound to: none, it lives only while that action runs.</summary>
    private const long HeldActionResolution = -1;

    /// <summary>One owner's answer for one Oathbreaker a held cast or activation would move.</summary>
    private readonly record struct HeldActionAnswer(CardInstanceId Card, long Version, ZoneKind To, bool CommandZone);

    /// <summary>
    /// A pending question about a held cast or activation: the Oathbreaker asked now (card, zone-move version, destination),
    /// the answers given before it, the card a random discard cost already picked, and the action as it was submitted.
    /// </summary>
    private readonly record struct OathbreakerHeldAction(CardInstanceId Card, long Version, ZoneKind To, HeldActionAnswer[] Answers,
        CardInstanceId? RandomDiscard, GameAction Action, string Json);

    private static bool IsOathbreakerHeldActionQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(OathbreakerHeldActionPrefix, StringComparison.Ordinal) == true;

    // ------------------------------------------------------------------ what a cost payment moves

    /// <summary>
    /// The cards a cast or an activation puts into a hand, a graveyard or exile while its costs are paid in this very call,
    /// read from the action and the current state as the payment reads them; empty when the payment waits for a question
    /// (<see cref="CastCostMoves"/>) and for every other action.
    /// </summary>
    private IReadOnlyList<(CardInstanceId Card, ZoneKind To)> CostMovesOf(MatchState state, GameAction action, CardInstanceId? randomDiscard) =>
        action switch
        {
            PlayCardAction play => CastCostMoves(state, play),
            ActivateAbilityAction activate => ActivationCostMoves(state, activate, randomDiscard),
            _ => [],
        };

    /// <summary>
    /// <c>CastCard</c>'s card costs when it pays them at once: an announced payment, or no mana due. A land is played without
    /// costs; a divided-damage spell, and a cast whose mana is still due without an announced payment, wait for their payment
    /// question (<see cref="UnpaidSpellCostMoves"/> reads what that answer pays).
    /// </summary>
    private IReadOnlyList<(CardInstanceId Card, ZoneKind To)> CastCostMoves(MatchState state, PlayCardAction play)
    {
        if (state.Cards.TryGet(play.Card) is not { } card
            || play.ChosenCostCards.Count == 0 && !Escape.IsChosen(play.ChosenModes) && Convoke.ChoiceOf(play.ChosenModes) is not { Count: > 0 })
            return [];
        if (!BindSplitCast(state.Cards.GetDefinition(play.Card), play.ChosenModes, out var def, out _).Accepted || IsLand(def))
            return [];
        // CastCard turns a morph cast face down before it reads the cost; read it the same way, then put the card back as it was.
        var faceDown = card.IsFaceDown;
        if (Morph.IsChosen(play.ChosenModes)) card.IsFaceDown = true;
        string? costError;
        MagicMana.ManaCost cost;
        try { costError = SpellCostFor(state, card, def, play.Player, play.ChosenModes, out cost, play.Targets, play.PlayerTargets.Count, play.StackTargets); }
        finally { card.IsFaceDown = faceDown; }
        if (costError is not null)
            return [];
        var bestow = BestowRecipe.IsChoice(play.ChosenModes) ? BestowRecipe.Read(def) : null;
        var blastMode = ElementalBlastRecipe.Candidate(def)?.Select(play.ChosenModes);
        var overloaded = Overload.IsChosen(play.ChosenModes) ? Overload.Program(def, _pool.AsSpellAbility(def)) : null;
        var spellAbility = overloaded ?? blastMode?.Ability ?? (bestow is null ? _pool.AsSpellAbility(def) : BestowRecipe.AsAuraSpell(def, bestow));
        if (spellAbility.Targets is [DividedDamageTargetSpec] || play.ChosenPayment is not { Count: > 0 } && cost.TotalRequired > 0)
            return [];
        return CastingCardCostMoves(state, card.Id, play.ChosenCostCards, play.ChosenModes, play.Player);
    }

    /// <summary>
    /// The card costs <c>PaySpell</c> pays when the payment question of an unpaid spell is answered with a payment (a refusal
    /// puts the spell back and pays nothing).
    /// </summary>
    private IReadOnlyList<(CardInstanceId Card, ZoneKind To)> UnpaidSpellCostMoves(MatchState state, UnpaidSpellCost spell)
    {
        if (state.Stack.FirstOrDefault(entry => entry.Id == spell.Entry) is not { } entry || state.Cards.TryGet(spell.Card) is null)
            return [];
        var cards = MagicCastingSacrificeCosts.Knows(state.Cards.GetDefinition(spell.Card)) ? CastingSacrifices(spell) : CastingDiscards(spell);
        return CastingCardCostMoves(state, spell.Card, cards, entry.Resolution.ChosenModes, spell.Payer);
    }

    /// <summary>
    /// <c>PayCastingCardCosts</c> in its own order - escape's exile, jump-start's or retrace's discard, casualty's sacrifice,
    /// conspire's taps, sneak's or web-slinging's return, emerge's and bargain's sacrifice, else the spell's own discard or
    /// sacrifice cost - and then delve's exile as the cast completes (<c>Convoke.Tap</c>).
    /// </summary>
    private static List<(CardInstanceId Card, ZoneKind To)> CastingCardCostMoves(MatchState state, CardInstanceId source,
        IReadOnlyList<CardInstanceId> cards, IReadOnlyList<string> modes, PlayerId payer)
    {
        var moves = new List<(CardInstanceId Card, ZoneKind To)>();
        bool On(CardInstanceId id, ZoneKind zone) => state.Cards.TryGet(id) is { } card && card.Zone.Kind == zone;
        if (Escape.IsChosen(modes) && Escape.CostOf(state.Cards.GetDefinition(source)) is { } escape)
            moves.AddRange((Escape.Exiled(state, payer, source, escape.Exile, cards) ?? []).Select(id => (id, ZoneKind.Exile)));
        else if (JumpStart.IsChosen(modes) || Retrace.IsChosen(modes))
            moves.AddRange(cards.Where(id => On(id, ZoneKind.Hand)).Select(id => (id, ZoneKind.Graveyard)));
        else if (Casualty.IsChosen(modes))
            moves.AddRange(cards.Where(id => On(id, ZoneKind.Battlefield)).Select(id => (id, ZoneKind.Graveyard)));
        else if (Conspire.IsChosen(modes)) { }
        else if (Sneak.IsChosen(modes) || WebSlinging.IsChosen(modes) || BorderpostAltCost.IsChosen(modes))
            moves.AddRange(cards.Where(id => On(id, ZoneKind.Battlefield)).Select(id => (id, ZoneKind.Hand)));
        else if (Emerge.CreatureIn(modes) is not null || Bargain.IsChosen(modes))
            moves.AddRange(cards.Where(id => On(id, ZoneKind.Battlefield)).Select(id => (id, ZoneKind.Graveyard)));
        else
            // A discard (MagicCastingDiscardCosts.Pay) or a sacrifice (Sacrifices.One): each to its owner's graveyard.
            moves.AddRange(cards.Select(id => (id, ZoneKind.Graveyard)));
        if (Convoke.KindOf(state.Cards.GetDefinition(source)) == Convoke.Kind.Delve && Convoke.ChoiceOf(modes) is { Count: > 0 } delved)
            moves.AddRange(delved.Where(id => On(id, ZoneKind.Graveyard)).Select(id => (id, ZoneKind.Exile)));
        return moves;
    }

    /// <summary>The ability <c>ActivateAbility</c> activates (the same lookup), or null.</summary>
    private ActivatedAbility? ActivatedAbilityOf(MatchState state, CardInstance card, string abilityId)
    {
        var def = state.Cards.GetDefinition(card.Id);
        return card.Zone.Kind == ZoneKind.Hand
            ? _pool.GetActivatedAbilities(def).FirstOrDefault(a => a.Id == abilityId && (CyclingRecipe.Supports(def, a) || GraveyardActivations.IsHandAbility(a)))
            : card.Zone.Kind == ZoneKind.Graveyard
                ? _pool.GetActivatedAbilities(def).FirstOrDefault(a => a.Id == abilityId && GraveyardActivations.IsGraveyardAbility(a))
                : card.Zone.Kind == ZoneKind.CommandZone
                ? CommandZoneNinjutsuOf(state, card, abilityId)
                : card.IsFaceDown && Morph.IsUnmorphId(abilityId) && Morph.UnmorphOf(def) is { } unmorph
                    ? unmorph
                    : GetCurrentActivatedAbilities(state, card).FirstOrDefault(a => a.Id == abilityId);
    }

    /// <summary>
    /// <c>MagicCardPool.PayAbilityCosts</c>, cost by cost: the selected cards discarded, sacrificed, returned or exiled from
    /// the graveyard, the source discarded, exiled or sacrificed, the chosen discard or sacrifice, and the card a random
    /// discard picked (<paramref name="randomDiscard"/>). A Vanguard ability is paid by the Vanguard partial, which never
    /// plays together with Oathbreaker.
    /// </summary>
    private IReadOnlyList<(CardInstanceId Card, ZoneKind To)> ActivationCostMoves(MatchState state, ActivateAbilityAction activate,
        CardInstanceId? randomDiscard)
    {
        if (IsVanguardActivation(state, activate) || state.Cards.TryGet(activate.Card) is not { } source
            || ActivatedAbilityOf(state, source, activate.AbilityId) is not { } ability)
            return [];
        var cards = activate.ChosenCostCards;
        var moves = new List<(CardInstanceId Card, ZoneKind To)>();
        foreach (var cost in ability.Costs)
            switch (cost)
            {
                case SelectedCardsCost { Mode: SelectedCardsMode.Discard or SelectedCardsMode.Sacrifice }:
                    moves.AddRange(cards.Select(id => (id, ZoneKind.Graveyard)));
                    break;
                case SelectedCardsCost { Mode: SelectedCardsMode.Return }:
                    moves.AddRange(cards.Select(id => (id, ZoneKind.Hand)));
                    break;
                case SelectedCardsCost { Mode: SelectedCardsMode.None, Tap: false }:
                    moves.AddRange(cards.Select(id => (id, ZoneKind.Exile)));
                    break;
                case DiscardSelfCost:
                    moves.Add((source.Id, ZoneKind.Graveyard));
                    break;
                case DiscardHandCost:
                    moves.AddRange(state.Zone(ZoneId.Of(ZoneKind.Hand, activate.Player)).Order
                        .Select(id => (id, ZoneKind.Graveyard)));
                    break;
                case ExileSelfFromGraveyardCost or ExileSourceActivationCost:
                    moves.Add((source.Id, ZoneKind.Exile));
                    break;
                case RandomDiscardCost when randomDiscard is { } picked:
                    moves.Add((picked, ZoneKind.Graveyard));
                    break;
                case DiscardCost or SacrificeCreatureActivationCost or SacrificeSubtypeActivationCost or SacrificeDesertActivationCost
                    or SacrificeLandActivationCost or SacrificeArtifactActivationCost when cards.Count > 0:
                    moves.Add((cards[0], ZoneKind.Graveyard));
                    break;
                case SacrificeCost when source.Zone.Kind == ZoneKind.Battlefield:
                    moves.Add((source.Id, ZoneKind.Graveyard));
                    break;
            }
        return moves;
    }

    /// <summary>
    /// Whether an activation pays a random discard from a hand that no earlier cost of the same payment changes (only then is
    /// the pick drawn in advance; the gate refuses an ability whose random discard follows another hand cost).
    /// </summary>
    internal static bool PaysPlainRandomDiscard(ActivatedAbility ability)
    {
        foreach (var cost in ability.Costs)
        {
            if (cost is RandomDiscardCost) return true;
            if (cost is DiscardSelfCost or DiscardHandCost or DiscardCost or SelectedCardsCost { Mode: SelectedCardsMode.Discard or SelectedCardsMode.Return })
                return false;
        }
        return false;
    }

    /// <summary>
    /// The card the activation's random discard cost will discard, drawn now from the random source exactly as
    /// <see cref="RandomDiscardCost.Pay"/> draws it, when the payer's hand holds a designated Oathbreaker; null otherwise
    /// (nothing is drawn, so every other game draws exactly as before).
    /// </summary>
    private CardInstanceId? PredrawRandomDiscard(MatchState state, ActivateAbilityAction activate, IEffectRuntime runtime)
    {
        if (Commander is not { } commander || IsVanguardActivation(state, activate) || state.Cards.TryGet(activate.Card) is not { } source
            || ActivatedAbilityOf(state, source, activate.AbilityId) is not { } ability || !PaysPlainRandomDiscard(ability))
            return null;
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, activate.Player)).Order.ToArray();
        if (hand.Length == 0 || !hand.Any(commander.IsDesignatedCommander))
            return null;
        return hand[runtime.Rng.NextUnbiasedInt(hand.Length)];
    }

    // ------------------------------------------------------------------ the held action

    /// <summary>The first move of a designated Oathbreaker into a zone 906.10 replaces that has no answer yet.</summary>
    private (CardInstanceId Card, long Version, ZoneKind To)? NextUnansweredCostMove(MatchState state,
        IReadOnlyList<(CardInstanceId Card, ZoneKind To)> moves, IReadOnlyList<HeldActionAnswer> answers)
    {
        if (Commander is not { } commander)
            return null;
        foreach (var (id, to) in moves)
        {
            if (state.Cards.TryGet(id) is not { IsToken: false } card || !commander.IsDesignatedCommander(id)
                || !state.TryGetPlayer(card.Owner, out var owner) || owner.HasLost || !IsReplaceableCommanderMove(to))
                continue;
            var version = _commanderReturnMoves.GetValueOrDefault(id);
            if (answers.Any(answer => answer.Card == id && answer.Version == version && answer.To == to))
                continue;
            return (id, version, to);
        }
        return null;
    }

    /// <summary>
    /// <c>Execute</c> hook of a cast and an activation (an Oathbreaker or a Commander-family match): a payment that would move a
    /// designated Oathbreaker or commander into a zone its owner may replace (906.10; CR 903.9b) asks its owner first and holds
    /// the action; an activation whose random discard was picked in advance is run here with that pick. Returns true when it
    /// handled the action.
    /// </summary>
    private bool HandlesOathbreakerCostMove(MatchState state, GameAction action, IEffectRuntime runtime)
    {
        if (Commander is null)
            return false;
        // A random discard goes to a graveyard, which only Oathbreaker replaces before the move (CR 903.9a is state-based).
        var pick = IsOathbreakerMatch && action is ActivateAbilityAction activate ? PredrawRandomDiscard(state, activate, runtime) : null;
        if (NextUnansweredCostMove(state, CostMovesOf(state, action, pick), []) is { } next)
        {
            AskHeldAction(state, runtime, next, [], pick, action);
            return true;
        }
        if (pick is null)
            return false;
        RunHeldAction(state, action, pick, runtime);
        return true;
    }

    /// <summary>Runs a held action as <c>Execute</c> would, with the random discard it already picked.</summary>
    private void RunHeldAction(MatchState state, GameAction action, CardInstanceId? pick, IEffectRuntime runtime)
    {
        switch (action)
        {
            case PlayCardAction play:
                CastCard(state, play, runtime);
                break;
            case ActivateAbilityAction activate:
                RandomDiscardCost.Predrawn = pick;
                try { ActivateAbility(state, activate, runtime); }
                finally { RandomDiscardCost.Predrawn = null; }
                break;
        }
    }

    /// <summary>
    /// Asks the owner of the next Oathbreaker the held action would move. A payment question already open (a mana ability
    /// activated while paying) waits behind it.
    /// </summary>
    private void AskHeldAction(MatchState state, IEffectRuntime runtime, (CardInstanceId Card, long Version, ZoneKind To) next,
        IReadOnlyList<HeldActionAnswer> answers, CardInstanceId? pick, GameAction action)
    {
        var json = JsonSerializer.Serialize(action, ReplayJson.Options);
        var plain = CommanderMoveQuestion(runtime, state.Cards.Get(next.Card), next.To,
            OathbreakerHeldActionKey(next.Card, next.Version, next.To, answers, pick, json));
        // CR 601.2a-c, 602.2a: what is being cast or activated is public as its costs are paid; the owner reads it here.
        var question = HeldActionQuestion(state, action, next.To, plain);
        runtime.CreateDecision(question);
        if (state.PendingDecisions.Count > 1)
            state.ReplacePendingDecisions([question, .. state.PendingDecisions.Where(request => request.Id != question.Id)]);
    }

    /// <summary>
    /// The held action's question with its public announcement (CR 601.2a-c, 602.2a): who casts which spell (with its chosen
    /// mode) or activates which ability of which card, and its targets, then the command zone question - one whole sentence
    /// pair per shape, holes only for names and quoted card text, written where the question is built so the server-text
    /// catalogue reads every shape. A face-down spell or source keeps its face hidden (CR 708.4) and has sentences of its
    /// own; a spell cast face down has no text, so no targets (CR 702.37c).
    /// </summary>
    private DecisionRequest HeldActionQuestion(MatchState state, GameAction action, ZoneKind to, DecisionRequest plain)
    {
        var actor = state.TryGetPlayer(action.Player, out var player) ? player.DisplayName : action.Player.ToString();
        var cast = action is PlayCardAction;
        var card = HeldActionAnnouncedCard(state, action);
        var faceDown = card is null;
        var targets = HeldActionTargets(state, action);
        return new DecisionRequest(plain.Id, plain.Player, plain.Kind, (IsOathbreakerMatch, to, cast, faceDown, targets.Length > 0) switch
        {
            (false, ZoneKind.Hand, true, false, false) =>
                $"{actor} is casting {card}. Put your commander into the command zone instead of your hand? (CR 903.9b)",
            (false, ZoneKind.Hand, true, false, true) =>
                $"{actor} is casting {card} targeting {targets}. Put your commander into the command zone instead of your hand? (CR 903.9b)",
            (false, ZoneKind.Hand, true, true, _) =>
                $"{actor} is casting a face-down card. Put your commander into the command zone instead of your hand? (CR 903.9b)",
            (false, ZoneKind.Hand, false, false, false) =>
                $"{actor} is activating an ability of {card}. Put your commander into the command zone instead of your hand? (CR 903.9b)",
            (false, ZoneKind.Hand, false, false, true) =>
                $"{actor} is activating an ability of {card} targeting {targets}. Put your commander into the command zone instead of your hand? (CR 903.9b)",
            (false, ZoneKind.Hand, false, true, false) =>
                $"{actor} is activating an ability of a face-down card. Put your commander into the command zone instead of your hand? (CR 903.9b)",
            (false, ZoneKind.Hand, false, true, true) =>
                $"{actor} is activating an ability of a face-down card targeting {targets}. Put your commander into the command zone instead of your hand? (CR 903.9b)",
            (false, _, true, false, false) =>
                $"{actor} is casting {card}. Put your commander into the command zone instead of your library? (CR 903.9b)",
            (false, _, true, false, true) =>
                $"{actor} is casting {card} targeting {targets}. Put your commander into the command zone instead of your library? (CR 903.9b)",
            (false, _, true, true, _) =>
                $"{actor} is casting a face-down card. Put your commander into the command zone instead of your library? (CR 903.9b)",
            (false, _, false, false, false) =>
                $"{actor} is activating an ability of {card}. Put your commander into the command zone instead of your library? (CR 903.9b)",
            (false, _, false, false, true) =>
                $"{actor} is activating an ability of {card} targeting {targets}. Put your commander into the command zone instead of your library? (CR 903.9b)",
            (false, _, false, true, false) =>
                $"{actor} is activating an ability of a face-down card. Put your commander into the command zone instead of your library? (CR 903.9b)",
            (false, _, false, true, true) =>
                $"{actor} is activating an ability of a face-down card targeting {targets}. Put your commander into the command zone instead of your library? (CR 903.9b)",
            (true, ZoneKind.Hand, true, false, false) =>
                $"{actor} is casting {card}. Put your Oathbreaker into the command zone instead of your hand?",
            (true, ZoneKind.Hand, true, false, true) =>
                $"{actor} is casting {card} targeting {targets}. Put your Oathbreaker into the command zone instead of your hand?",
            (true, ZoneKind.Hand, true, true, _) =>
                $"{actor} is casting a face-down card. Put your Oathbreaker into the command zone instead of your hand?",
            (true, ZoneKind.Hand, false, false, false) =>
                $"{actor} is activating an ability of {card}. Put your Oathbreaker into the command zone instead of your hand?",
            (true, ZoneKind.Hand, false, false, true) =>
                $"{actor} is activating an ability of {card} targeting {targets}. Put your Oathbreaker into the command zone instead of your hand?",
            (true, ZoneKind.Hand, false, true, false) =>
                $"{actor} is activating an ability of a face-down card. Put your Oathbreaker into the command zone instead of your hand?",
            (true, ZoneKind.Hand, false, true, true) =>
                $"{actor} is activating an ability of a face-down card targeting {targets}. Put your Oathbreaker into the command zone instead of your hand?",
            (true, ZoneKind.Library, true, false, false) =>
                $"{actor} is casting {card}. Put your Oathbreaker into the command zone instead of your library?",
            (true, ZoneKind.Library, true, false, true) =>
                $"{actor} is casting {card} targeting {targets}. Put your Oathbreaker into the command zone instead of your library?",
            (true, ZoneKind.Library, true, true, _) =>
                $"{actor} is casting a face-down card. Put your Oathbreaker into the command zone instead of your library?",
            (true, ZoneKind.Library, false, false, false) =>
                $"{actor} is activating an ability of {card}. Put your Oathbreaker into the command zone instead of your library?",
            (true, ZoneKind.Library, false, false, true) =>
                $"{actor} is activating an ability of {card} targeting {targets}. Put your Oathbreaker into the command zone instead of your library?",
            (true, ZoneKind.Library, false, true, false) =>
                $"{actor} is activating an ability of a face-down card. Put your Oathbreaker into the command zone instead of your library?",
            (true, ZoneKind.Library, false, true, true) =>
                $"{actor} is activating an ability of a face-down card targeting {targets}. Put your Oathbreaker into the command zone instead of your library?",
            (true, ZoneKind.Graveyard, true, false, false) =>
                $"{actor} is casting {card}. Put your Oathbreaker into the command zone instead of your graveyard?",
            (true, ZoneKind.Graveyard, true, false, true) =>
                $"{actor} is casting {card} targeting {targets}. Put your Oathbreaker into the command zone instead of your graveyard?",
            (true, ZoneKind.Graveyard, true, true, _) =>
                $"{actor} is casting a face-down card. Put your Oathbreaker into the command zone instead of your graveyard?",
            (true, ZoneKind.Graveyard, false, false, false) =>
                $"{actor} is activating an ability of {card}. Put your Oathbreaker into the command zone instead of your graveyard?",
            (true, ZoneKind.Graveyard, false, false, true) =>
                $"{actor} is activating an ability of {card} targeting {targets}. Put your Oathbreaker into the command zone instead of your graveyard?",
            (true, ZoneKind.Graveyard, false, true, false) =>
                $"{actor} is activating an ability of a face-down card. Put your Oathbreaker into the command zone instead of your graveyard?",
            (true, ZoneKind.Graveyard, false, true, true) =>
                $"{actor} is activating an ability of a face-down card targeting {targets}. Put your Oathbreaker into the command zone instead of your graveyard?",
            (true, _, true, false, false) =>
                $"{actor} is casting {card}. Put your Oathbreaker into the command zone instead of exile?",
            (true, _, true, false, true) =>
                $"{actor} is casting {card} targeting {targets}. Put your Oathbreaker into the command zone instead of exile?",
            (true, _, true, true, _) =>
                $"{actor} is casting a face-down card. Put your Oathbreaker into the command zone instead of exile?",
            (true, _, false, false, false) =>
                $"{actor} is activating an ability of {card}. Put your Oathbreaker into the command zone instead of exile?",
            (true, _, false, false, true) =>
                $"{actor} is activating an ability of {card} targeting {targets}. Put your Oathbreaker into the command zone instead of exile?",
            (true, _, false, true, false) =>
                $"{actor} is activating an ability of a face-down card. Put your Oathbreaker into the command zone instead of exile?",
            (true, _, false, true, true) =>
                $"{actor} is activating an ability of a face-down card targeting {targets}. Put your Oathbreaker into the command zone instead of exile?",
        }, plain.Options, plain.MinSelections, plain.MaxSelections, plain.AbilityId);
    }

    /// <summary>
    /// The announced card: a spell's name with its chosen mode's printed sentence (CR 601.2b), an activated ability's source
    /// with the ability's printed text; null for a spell cast face down or a face-down source, whose face stays hidden
    /// (CR 708.4; MagicCardNames' rule).
    /// </summary>
    private string? HeldActionAnnouncedCard(MatchState state, GameAction action)
    {
        switch (action)
        {
            case PlayCardAction play when state.Cards.TryGet(play.Card) is { } spell:
            {
                if (Morph.IsChosen(play.ChosenModes) || IsFaceDownObject(spell)) return null;
                var name = MagicCardNames.Name(state, spell);
                var mode = _pool.ModalSpellModes(state.Cards.GetDefinition(spell.Id))
                    ?.FirstOrDefault(candidate => play.ChosenModes.Contains(candidate.Choice, StringComparer.Ordinal))?.Label;
                return mode is null ? name : $"{name} (\"{mode}\")";
            }
            case ActivateAbilityAction activate when state.Cards.TryGet(activate.Card) is { } source:
            {
                if (IsFaceDownObject(source)) return null;
                var name = MagicCardNames.Name(state, source);
                var text = ActivatedAbilityOf(state, source, activate.AbilityId)?.Text;
                return string.IsNullOrWhiteSpace(text) ? name : $"{name} (\"{text}\")";
            }
            default:
                return action.Player.ToString();
        }
    }

    /// <summary>The chosen targets, as names (players by their display names, face-down objects hidden), in announcement order.</summary>
    private static string HeldActionTargets(MatchState state, GameAction action)
    {
        var (cards, stack, players) = action switch
        {
            PlayCardAction play => (play.Targets, play.StackTargets, play.PlayerTargets),
            ActivateAbilityAction activate => (activate.Targets, activate.StackTargets, activate.PlayerTargets),
            _ => ([], [], []),
        };
        var names = new List<string>();
        foreach (var id in cards.Where(id => id.IsValid))
            if (state.Cards.TryGet(id) is { } target) names.Add(MagicCardNames.Name(state, target));
        foreach (var id in stack)
            if (state.Stack.FirstOrDefault(entry => entry.Id == id) is { } entry && state.Cards.TryGet(entry.SourceCard) is { } spell)
                names.Add(MagicCardNames.Name(state, spell));
        foreach (var id in players)
            names.Add(state.TryGetPlayer(id, out var seat) ? seat.DisplayName : id.ToString());
        return string.Join(", ", names);
    }

    private static string OathbreakerHeldActionKey(CardInstanceId card, long version, ZoneKind to, IReadOnlyList<HeldActionAnswer> answers,
        CardInstanceId? pick, string json) =>
        FormattableString.Invariant($"{OathbreakerHeldActionPrefix}{card.Value}:{version}:{(int)to}:")
        + (answers.Count == 0 ? "-" : string.Join(',', answers.Select(answer =>
            FormattableString.Invariant($"{answer.Card.Value}/{answer.Version}/{(int)answer.To}/{(answer.CommandZone ? 1 : 0)}"))))
        + FormattableString.Invariant($":{pick?.Value ?? 0}:") + json;

    private static bool IsCostMoveZone(int zone) =>
        (ZoneKind)zone is ZoneKind.Hand or ZoneKind.Library or ZoneKind.Graveyard or ZoneKind.Exile;

    private static bool TryReadOathbreakerHeldAction(DecisionRequest request, out OathbreakerHeldAction held)
    {
        held = default;
        return IsOathbreakerHeldActionQuestion(request) && TryReadOathbreakerHeldAction(request.AbilityId!, out held);
    }

    /// <summary>The held action a question key names (also read from a saved match, MagicRules.HeldQuestionSnapshots.cs).</summary>
    private static bool TryReadOathbreakerHeldAction(string key, out OathbreakerHeldAction held)
    {
        held = default;
        if (!key.StartsWith(OathbreakerHeldActionPrefix, StringComparison.Ordinal))
            return false;
        var fields = key[OathbreakerHeldActionPrefix.Length..].Split(':', 6);
        if (fields.Length != 6
            || !long.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var card) || card <= 0
            || !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var zone) || !IsCostMoveZone(zone)
            || !long.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out var pick))
            return false;
        var answers = new List<HeldActionAnswer>();
        if (fields[3] != "-")
            foreach (var part in fields[3].Split(','))
            {
                var values = part.Split('/');
                if (values.Length != 4
                    || !long.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out var answered) || answered <= 0
                    || !long.TryParse(values[1], NumberStyles.None, CultureInfo.InvariantCulture, out var answeredVersion)
                    || !int.TryParse(values[2], NumberStyles.None, CultureInfo.InvariantCulture, out var answeredZone) || !IsCostMoveZone(answeredZone)
                    || values[3] is not ("0" or "1") || answers.Any(answer => answer.Card.Value == answered))
                    return false;
                answers.Add(new HeldActionAnswer(new CardInstanceId(answered), answeredVersion, (ZoneKind)answeredZone, values[3] == "1"));
            }
        GameAction? action;
        // A key that does not hold a recorded cast or activation, written exactly as the replay writes it, is bound to nothing.
        try { action = ReplayJson.DeserializeAction(fields[5]); }
        catch (Exception) { return false; }
        if (action is not (PlayCardAction or ActivateAbilityAction) || JsonSerializer.Serialize(action, ReplayJson.Options) != fields[5])
            return false;
        held = new OathbreakerHeldAction(new CardInstanceId(card), version, (ZoneKind)zone, [.. answers],
            pick > 0 ? new CardInstanceId(pick) : null, action, fields[5]);
        return key == OathbreakerHeldActionKey(held.Card, held.Version, held.To, held.Answers, held.RandomDiscard, held.Json);
    }

    /// <summary>
    /// Whether a held cast or activation's question is still bound: its card is a designated Oathbreaker in the same zone
    /// object, its owner is asked, the held action still moves it there - and every Oathbreaker answered before - and it is
    /// the first one without an answer; the actor and the owner are still in the game.
    /// </summary>
    private bool IsBoundOathbreakerHeldAction(MatchState state, DecisionRequest question, out OathbreakerHeldAction held)
    {
        if (!TryReadOathbreakerHeldAction(question, out held) || question.Kind != DecisionKind.YesNo || question.Options.Count != 2
            || !question.Options.Select(option => option.Id).SequenceEqual(new[] { CommanderMoveOption, DecisionOptions.Decline })
            || state.Cards.TryGet(held.Card) is not { IsToken: false } card || card.Owner != question.Player
            || !state.TryGetPlayer(question.Player, out var owner) || owner.HasLost
            || !state.TryGetPlayer(held.Action.Player, out var actor) || actor.HasLost
            // The actor could have submitted it now: they hold priority, or they pay a cost of theirs (a mana ability).
            || !HeldActorMayAct(held.Action.Player, state.PriorityPlayer, state.PendingDecisions.Select(request => (request.Player, request.Kind)))
            || held.RandomDiscard is { } pick && (held.Action is not ActivateAbilityAction
                || state.Cards.TryGet(pick)?.Zone != ZoneId.Of(ZoneKind.Hand, held.Action.Player)))
            return false;
        var moves = CostMovesOf(state, held.Action, held.RandomDiscard);
        var answers = held.Answers;
        return answers.All(answer => Commander?.IsDesignatedCommander(answer.Card) == true
                && _commanderReturnMoves.GetValueOrDefault(answer.Card) == answer.Version && moves.Contains((answer.Card, answer.To)))
            && NextUnansweredCostMove(state, moves, answers) == (held.Card, held.Version, held.To);
    }

    /// <summary>
    /// Whether the actor of a held cast or activation could have submitted it in this state: the player with priority, or a
    /// player paying a cost of theirs (a mana ability activated while their payment question is open). Ties the action inside a
    /// question key to the match (second review, N3).
    /// </summary>
    private static bool HeldActorMayAct(PlayerId actor, PlayerId priority, IEnumerable<(PlayerId Player, DecisionKind Kind)> pending) =>
        actor == priority || pending.Any(open => open.Player == actor && open.Kind == DecisionKind.PayMana);

    private DecisionValidation ValidateOathbreakerHeldAction(MatchState state, DecisionRequest question, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(question, answer);
        if (!validation.Success) return validation;
        return IsBoundOathbreakerHeldAction(state, question, out _)
            ? DecisionValidation.Ok
            : DecisionValidation.Fail("This command zone choice is no longer bound to its card and the choice that would move it.");
    }

    /// <summary>
    /// The owner answered: the next Oathbreaker of the same payment is asked, or - after the last answer - the held action
    /// runs as it was submitted, with every answer applied at its move; an answer the payment did not use is dropped.
    /// </summary>
    private DecisionValidation ApplyOathbreakerHeldAction(MatchState state, DecisionRequest question, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateOathbreakerHeldAction(state, question, answer);
        if (!validation.Success) return validation;
        IsBoundOathbreakerHeldAction(state, question, out var held);
        var answers = held.Answers.Append(new HeldActionAnswer(held.Card, held.Version, held.To, answer.SelectedOptionIds[0] == CommanderMoveOption))
            .ToArray();
        // The held action must still be legal exactly as it was submitted (it is checked without its own question open).
        var pending = state.PendingDecisions.ToList();
        state.RemovePendingDecision(question.Id);
        if (!ValidatePlayerTargets(state, held.Action).Accepted || !Validate(state, held.Action).Accepted)
        {
            state.ReplacePendingDecisions(pending);
            return DecisionValidation.Fail("This command zone choice is no longer bound to its card and the choice that would move it.");
        }
        runtime.Emit(new DecisionMadeEvent(question.Id, question.Player, question.Kind.ToString()));
        if (NextUnansweredCostMove(state, CostMovesOf(state, held.Action, held.RandomDiscard), answers) is { } next)
        {
            AskHeldAction(state, runtime, next, answers, held.RandomDiscard, held.Action);
            return DecisionValidation.Ok;
        }
        foreach (var given in answers)
            _commanderMoveAnswers[given.Card] = (given.Version, HeldActionResolution, given.To, given.CommandZone);
        try { RunHeldAction(state, held.Action, held.RandomDiscard, runtime); }
        finally
        {
            foreach (var given in answers)
                if (_commanderMoveAnswers.TryGetValue(given.Card, out var left) && left.Resolution == HeldActionResolution)
                    _commanderMoveAnswers.Remove(given.Card);
        }
        return DecisionValidation.Ok;
    }

    /// <summary>State-based hook (with <c>ReopenHeldOathbreakerChoice</c>): a held action's question no longer bound is dropped.</summary>
    private void DropUnboundOathbreakerHeldActions(MatchState state)
    {
        foreach (var request in state.PendingDecisions.Where(IsOathbreakerHeldActionQuestion).ToArray())
            if (!IsBoundOathbreakerHeldAction(state, request, out _))
                state.RemovePendingDecision(request.Id);
    }
}
