// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The joint choices of the opposing team in the Archenemy team setup (CR 904.2 with more than one hero, which shares
/// team turns, CR 805): the schemes whose rulings say the opposing team chooses together.
/// </summary>
/// <remarks>
/// <para>
/// <b>Pay Tribute to Me</b> (ruling 2017-06-13): "The opposing team chooses one creature controlled by each player on that
/// team to sacrifice, then the chosen creatures are sacrificed simultaneously. If you control six or more lands, repeat this
/// process." <b>No One Will Hear Your Cries</b> (ruling 2017-06-13): "All of the other creatures are sacrificed
/// simultaneously after the opposing team chooses which creatures to keep." The team chooses for each of its players; when
/// the players of a team can't agree, its primary player makes the choice (CR 805.2), so the team's first seat still in the
/// game - the player who also declares the team's attacks and blocks - is asked once per teammate whose choice is open
/// (a teammate with one creature has nothing to choose). Everything chosen is sacrificed at once.
/// </para>
/// <para>
/// With one hero the team is that player and the scheme asks them as before. In Supervillain Rumble (no teams) the rulings
/// say "first the next player in turn order chooses a creature, then each other opponent in turn order does the same" -
/// the individual choices of <see cref="Edict"/>, made in turn order from the archenemy whose turn it is.
/// </para>
/// <para>
/// Every other scheme whose opponents choose says "of their choice" (Only Blood Ends Your Nightmares, Feed the Machine,
/// May Civilization Collapse, Surrender Your Thoughts) and keeps the individual choice. My Forces Are Innumerable already
/// lets the team's primary player pick two creatures among the team's (ruling 2017-06-13, <see cref="MyForcesAreInnumerable"/>).
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    private const string TeamStepPrefix = "team-";

    /// <summary>
    /// The players of the opposing team, in seat order and still in the game, when the archenemy's opponents share their
    /// turns as a team of more than one player; null otherwise (one hero, Supervillain Rumble, any other game).
    /// </summary>
    private static PlayerId[]? OpposingTeamOf(EffectContext ctx)
    {
        if (ctx.State.TurnTeams is null) return null;
        var opponents = ctx.Runtime.OpponentsOf(ctx.Controller);
        if (opponents.Count == 0 || ctx.State.TurnTeamOf(opponents[0]) is not { Count: > 1 } team) return null;
        return team.Where(player => ctx.State.TryGetPlayer(player, out var seat) && !seat.HasLost && opponents.Contains(player)).ToArray();
    }

    /// <summary>Whether a scheme question belongs to a joint team choice (its step was written by <see cref="TeamEdict"/>).</summary>
    private static bool IsTeamStep(string step) => step.StartsWith(TeamStepPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Pay Tribute to Me with an opposing team: the team chooses one creature of each of its players, they are sacrificed
    /// together, and with six or more lands - counted as this round ends - the team does it again.
    /// </summary>
    private bool TeamPayTributeToMe(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var resume = answer is { } a ? (Round.Parse(step), a.Request, a.Answer) : ((Round, DecisionRequest, DecisionAnswer)?)null;
        if (resume is null || resume.Value.Item1.Tag == TeamStepPrefix + "first")
        {
            if (TeamEdict(ctx, TeamStepPrefix + "first", keep: false, resume)) return true;
            if (LandsControlledBy(ctx.State, ctx.Controller) < 6) return false;
            return TeamEdict(ctx, TeamStepPrefix + "second", keep: false, null);
        }
        return TeamEdict(ctx, TeamStepPrefix + "second", keep: false, resume);
    }

    /// <summary>No One Will Hear Your Cries with an opposing team: the team chooses the creature each of its players keeps.</summary>
    private bool TeamNoOneWillHearYourCries(EffectContext ctx, string step, (DecisionRequest Request, DecisionAnswer Answer)? answer)
    {
        var resume = answer is { } a ? (Round.Parse(step), a.Request, a.Answer) : ((Round, DecisionRequest, DecisionAnswer)?)null;
        return TeamEdict(ctx, TeamStepPrefix + "keep", keep: true, resume);
    }

    /// <summary>
    /// One round of a joint team choice: for each player of the opposing team in seat order the team's primary player picks
    /// one creature that player controls (to sacrifice, or with <paramref name="keep"/> to keep while the rest go); a
    /// player with one creature has it picked without a question. Then everything to be sacrificed is sacrificed at once.
    /// Returns true while a question is open.
    /// </summary>
    private bool TeamEdict(EffectContext ctx, string tag, bool keep, (Round Round, DecisionRequest Request, DecisionAnswer Answer)? resume)
    {
        var state = ctx.State;
        var team = OpposingTeamOf(ctx) ?? [];
        var chosen = resume?.Round.Chosen ?? [];
        var start = 0;
        if (resume is { } back)
        {
            chosen.AddRange(Chosen(back.Request, back.Answer));
            start = Array.IndexOf(team, back.Round.Last) + 1;
            // The player whose creature was just chosen left the game meanwhile: carry on after their seat.
            if (start == 0) start = team.Count(player => player.Value < back.Round.Last.Value);
        }
        for (var index = start; index < team.Length; index++)
        {
            var member = team[index];
            var creatures = state.Battlefields.Where(card => card.Controller == member && Creature(state, card))
                .OrderBy(card => card.Id.Value).ToArray();
            if (creatures.Length == 0) continue;
            if (creatures.Length == 1)
            {
                chosen.Add(creatures[0].Id.Value);
                continue;
            }
            var chooser = team.First(player => !state.Player(player).HasLost);
            var name = state.Player(member).DisplayName;
            var options = creatures.Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                card.IsFaceDown ? "Face-down creature" : state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();
            var encoded = new Round(tag, member, chosen, string.Empty).Encode();
            if (keep)
                AskScheme(ctx, chooser, DecisionKind.ChooseCard, $"Choose the creature {name} keeps; that player sacrifices the rest.",
                    options, 1, 1, encoded);
            else if (tag == TeamStepPrefix + "second")
                AskScheme(ctx, chooser, DecisionKind.ChooseCard, $"Choose another creature {name} controls for your team to sacrifice.",
                    options, 1, 1, encoded);
            else
                AskScheme(ctx, chooser, DecisionKind.ChooseCard, $"Choose a creature {name} controls for your team to sacrifice.",
                    options, 1, 1, encoded);
            return true;
        }

        var picked = chosen.ToHashSet();
        var victims = keep
            ? state.Battlefields.Where(card => team.Contains(card.Controller) && Creature(state, card) && !picked.Contains(card.Id.Value))
                .Select(card => card.Id).ToArray()
            : chosen.Select(id => new CardInstanceId(id)).Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray();
        if (victims.Length == 1) Sacrifices.One(ctx.Runtime, victims[0]);
        else if (victims.Length > 1) Sacrifices.Together(ctx.Runtime, victims);
        return false;
    }
}
