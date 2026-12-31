// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // Convoke for a spell with {X} in its cost (Chord of Calling, CR 702.51 and 107.3): the convoking creatures pay part of the
    // total cost with X chosen, so an X above what the mana alone pays is a legal announcement and is offered too. One
    // offer per X whose cost the fewest creatures make payable; X stops where even every creature and all mana fall short.
    private IEnumerable<LegalAction> GetConvokeXActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            var kind = Convoke.KindOf(def);
            if (kind == Convoke.Kind.None || IsLand(def) || !RequiresX(def) || MagicCastingSacrificeCosts.Knows(def)) continue;
            var card = state.Cards.Get(id);
            // What pays beside the mana: untapped creatures (convoke), untapped artifacts (improvise), graveyard cards (delve).
            var creatures = kind == Convoke.Kind.Delve ? state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.Count
                : state.Battlefields.Count(permanent => permanent.Controller == player && !permanent.IsTapped
                    && MagicRules.HasCurrentType(state, permanent.Id, kind == Convoke.Kind.Improvise ? MagicCardTypes.Artifact : MagicCardTypes.Creature));
            if (creatures == 0) continue;
            var reach = (int)Math.Min(30, MagicMana.Total(state, player) + creatures
                + state.Battlefields.Count(permanent => permanent.Controller == player && !permanent.IsTapped && IsCurrentLand(state, permanent)));
            for (var x = 0; x <= reach; x++)
            {
                string[] announced = [XValue.Choice(x)];
                if (SpellCostFor(state, card, def, player, announced, out var full) is not null) continue;
                if (Convoke.Plan(state, player, id, full) is not { } convoking) continue;
                foreach (var program in CastPrograms(def))
                {
                    string[] modes = [.. program.Modes, .. announced, Convoke.Choice(convoking)];
                    IEnumerable<PlayCardAction> plays = program.Targets.Count == 0
                        ? [new PlayCardAction { Player = player, Card = id, ChosenModes = modes }]
                        : EnumerateTargetCombinations(state, program.Targets, Teams, id).Select(combination => new PlayCardAction
                        {
                            Player = player, Card = id, ChosenModes = modes, Targets = combination.Cards, StackTargets = combination.Stack,
                            PlayerTargets = combination.Players,
                        });
                    foreach (var play in plays)
                        if (Validate(state, play).Accepted)
                            yield return new LegalAction(play, kind switch
                            {
                                Convoke.Kind.Delve => FormattableString.Invariant($"Play {def.Name} (X = {x}, delve {convoking.Count})"),
                                Convoke.Kind.Improvise => FormattableString.Invariant($"Play {def.Name} (X = {x}, improvise {convoking.Count})"),
                                _ => FormattableString.Invariant($"Play {def.Name} (X = {x}, convoke {convoking.Count})"),
                            }, def.Name);
                }
            }
        }
    }
}
