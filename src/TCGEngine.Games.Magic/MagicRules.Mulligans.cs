// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string OpeningPrefix = "mana:opening:";
    private const string OpeningAbility = "magic.opening:";
    private static bool OpeningInProgress(MatchState state) => state.Players.Count > 0
        && state.Players[0].Resources[OpeningPrefix + "active"] == 1;
    private static int OpeningValue(MatchState state, PlayerId player, string key) => state.Player(player).Resources[OpeningPrefix + key];
    private static void SetOpeningValue(MatchState state, PlayerId player, string key, int value) => state.Player(player).Resources.Set(OpeningPrefix + key, value);

    private static void BeginOpeningHands(MatchState state, MatchConfig config, IEffectRuntime runtime, bool freeFirstMulligan = false)
    {
        // Omission preserves legacy direct-engine fixtures; new room clients send their choice explicitly.
        var selected = config.Options.GetValueOrDefault(MagicMulligans.OptionKey, "none");
        var mode = MagicMulligans.Code(selected);
        // Without mulligans every hand is kept as drawn; the opening flow still runs when a hand holds a card that may begin
        // the game on the battlefield (CR 103.6a, OpeningHandPermanents).
        var openingActions = state.Players.Any(player => OpeningHandPermanents.Cards(state, player.Id).Any());
        if (mode == 0 && !openingActions) return;
        SetOpeningValue(state, state.Players[0].Id, "active", 1);
        if (mode == 0)
        {
            foreach (var player in state.Players) SetOpeningValue(state, player.Id, "kept", 1);
            AdvanceOpeningHands(state, runtime);
            return;
        }
        foreach (var player in state.Players)
        {
            SetOpeningValue(state, player.Id, "mode", mode);
            // CR 902.5a: a mulligan in a Vanguard game draws the vanguard-modified starting hand size.
            SetOpeningValue(state, player.Id, "size", StartingHandSizeOf(state, player.Id, config.StartingHandSize));
            // CR 103.5c: the first mulligan is free in a multiplayer game and in any Brawl game (903.12g).
            SetOpeningValue(state, player.Id, "free", state.Players.Count > 2 || freeFirstMulligan ? 1 : 0);
        }
        AdvanceOpeningHands(state, runtime);
    }

    private static void AskOpening(MatchState state, IEffectRuntime runtime, PlayerId player, string stage,
        DecisionKind kind, string prompt, IReadOnlyList<DecisionOption> options)
    {
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, kind, prompt, options,
            abilityId: OpeningAbility + stage));
    }

    private static void AdvanceOpeningHands(MatchState state, IEffectRuntime runtime)
    {
        if (!OpeningInProgress(state)) return;
        foreach (var request in state.PendingDecisions.Where(request => request.AbilityId?.StartsWith(OpeningAbility, StringComparison.Ordinal) == true
            && state.Player(request.Player).HasLost).ToArray()) state.RemovePendingDecision(request.Id);
        // CR 103.5 / 805.3a: declarations start with the starting player (team) and go on in turn order.
        var living = InOpeningOrder(state, state.Players.Where(player => !player.HasLost).ToArray());
        if (living.Length < 2)
        {
            foreach (var request in state.PendingDecisions.Where(request => request.AbilityId?.StartsWith(OpeningAbility, StringComparison.Ordinal) == true).ToArray()) state.RemovePendingDecision(request.Id);
            SetOpeningValue(state, state.Players[0].Id, "active", 0);
            return;
        }
        if (state.PendingDecisions.Any(request => request.AbilityId?.StartsWith(OpeningAbility, StringComparison.Ordinal) == true)) return;

        // Complete pending private bottom/scry choices before the next declaration round.
        foreach (var player in living)
        {
            if (OpeningValue(state, player.Id, "bottom") > 0)
            {
                var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, player.Id));
                var options = hand.Order.Select(id => new DecisionOption(id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    state.Cards.GetDefinition(id).Name, id)).ToArray();
                AskOpening(state, runtime, player.Id, "bottom", DecisionKind.ChooseCard,
                    $"Mulligan: choose the next card for the library bottom ({OpeningValue(state, player.Id, "bottom")} remaining).", options);
                return;
            }
            if (OpeningValue(state, player.Id, "scry") == 1 && living.All(seat => OpeningValue(state, seat.Id, "kept") == 1))
            {
                var library = state.Zone(ZoneId.Of(ZoneKind.Library, player.Id));
                if (library.Order.Count == 0) { SetOpeningValue(state, player.Id, "scry", 0); continue; }
                var name = state.Cards.GetDefinition(library.Order[0]).Name;
                AskOpening(state, runtime, player.Id, "scry", DecisionKind.ChooseOne,
                    $"Vancouver mulligan — scry 1: {name}", new[] { new DecisionOption("top", "Keep on top"), new DecisionOption("bottom", "Put on bottom") });
                return;
            }
        }
        var undecided = living.FirstOrDefault(player => OpeningValue(state, player.Id, "kept") == 0 && OpeningValue(state, player.Id, "choice") == 0);
        if (undecided is not null)
        {
            var paid = Math.Max(0, OpeningValue(state, undecided.Id, "count") - OpeningValue(state, undecided.Id, "free"));
            var size = OpeningValue(state, undecided.Id, "size");
            AskOpening(state, runtime, undecided.Id, "declare", DecisionKind.ChooseOne,
                $"Opening hand: keep or mulligan? {state.Zone(ZoneId.Of(ZoneKind.Hand, undecided.Id)).Order.Count} cards; {paid} counted mulligan(s).",
                new[] { new DecisionOption("keep", "Keep opening hand"), new DecisionOption("redraw", "Mulligan", Enabled: paid < size) });
            return;
        }
        var redraw = living.Where(player => OpeningValue(state, player.Id, "choice") == 2).ToArray();
        if (redraw.Length == 0)
        {
            // CR 103.6: once the mulligans are complete, each player in turn order (starting with the starting player) may
            // take the actions of cards in their opening hand; each card is offered once.
            foreach (var player in living)
                foreach (var card in OpeningHandPermanents.Cards(state, player.Id))
                {
                    var key = "begin:" + card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    if (OpeningValue(state, player.Id, key) != 0) continue;
                    SetOpeningValue(state, player.Id, key, 1);
                    var name = state.Cards.GetDefinition(card).Name;
                    AskOpening(state, runtime, player.Id, "begin", DecisionKind.ChooseOne,
                        $"Opening hand: begin the game with {name} on the battlefield?",
                        new[] { new DecisionOption("begin", $"Begin with {name} on the battlefield", card), new DecisionOption("keep", "Keep it in hand") });
                    return;
                }
            SetOpeningValue(state, state.Players[0].Id, "active", 0);
            return;
        }
        // No participant gets their next random hand before all declarations in this round are known.
        foreach (var player in redraw)
        {
            var count = OpeningValue(state, player.Id, "count") + 1;
            SetOpeningValue(state, player.Id, "count", count);
            var paid = Math.Max(0, count - OpeningValue(state, player.Id, "free"));
            var size = OpeningValue(state, player.Id, "size");
            var mode = OpeningValue(state, player.Id, "mode");
            // A redraw is the room's rule unchanged; the opening-hand assist shaped the first hand only (Setup).
            runtime.ShuffleZoneInto(ZoneId.Of(ZoneKind.Hand, player.Id), player.Id);
            runtime.DrawCard(player.Id, mode == 1 ? size : Math.Max(0, size - paid));
            if (mode == 1) SetOpeningValue(state, player.Id, "bottom", paid);
            SetOpeningValue(state, player.Id, "choice", 0);
        }
        AdvanceOpeningHands(state, runtime);
    }

    private static bool ApplyOpeningAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        if (request.AbilityId?.StartsWith(OpeningAbility, StringComparison.Ordinal) != true) return false;
        var selected = answer.SelectedOptionIds.Single();
        var player = request.Player;
        state.RemovePendingDecision(request.Id);
        switch (request.AbilityId[OpeningAbility.Length..])
        {
            case "declare":
                SetOpeningValue(state, player, "choice", selected == "redraw" ? 2 : 1);
                if (selected == "keep")
                {
                    SetOpeningValue(state, player, "kept", 1);
                    if (OpeningValue(state, player, "mode") == 2 && OpeningValue(state, player, "count") > OpeningValue(state, player, "free"))
                        SetOpeningValue(state, player, "scry", 1);
                }
                runtime.Log($"{player} {(selected == "keep" ? "keeps an opening hand" : "declares a mulligan")}.");
                break;
            case "bottom":
                var option = request.Options.Single(option => option.Id == selected);
                runtime.MoveCard(option.Card!.Value, ZoneId.Of(ZoneKind.Library, player));
                SetOpeningValue(state, player, "bottom", OpeningValue(state, player, "bottom") - 1);
                break;
            case "begin":
                if (selected == "begin" && request.Options.Single(option => option.Id == "begin").Card is { } begin
                    && state.Cards.TryGet(begin) is { } beginning && beginning.Zone == ZoneId.Of(ZoneKind.Hand, player))
                {
                    beginning.Controller = player;
                    runtime.MoveCard(begin, ZoneId.Battlefield);
                    runtime.Log($"{player} begins the game with {state.Cards.GetDefinition(begin).Name} on the battlefield.");
                }
                break;
            case "scry":
                if (selected == "bottom")
                {
                    var library = state.Zone(ZoneId.Of(ZoneKind.Library, player));
                    runtime.MoveCard(library.Order[0], library.Id);
                }
                SetOpeningValue(state, player, "scry", 0);
                break;
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, player, request.Kind.ToString()));
        AdvanceOpeningHands(state, runtime);
        return true;
    }
}
