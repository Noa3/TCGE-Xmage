// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Planechase with shared team turns (CR 901.12): a planar ability whose "you" is each member of the planar
/// controller's team (CR 901.12c, <see cref="PlanarTeamUse.EachMember"/>).
/// </summary>
/// <remarks>
/// <para>
/// The ability is still one object, controlled by the planar controller (CR 901.12c: "controlled by just one
/// player"), with its targets chosen once. As it resolves, each instruction is carried out by every member of the team
/// still in the game: choices first, in seat order, then the actions together (CR 805.6); draws one player after the
/// other (CR 805.6a); tokens the members create in one instruction enter the battlefield at the same time.
/// </para>
/// <para>
/// Only a team of two or more players takes this path; a game without shared team turns - every Planechase game
/// before this round - resolves its planar abilities exactly as it did.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>Chosen-mode prefix of a team choice already made on a suspended planar ability: <c>team:&lt;player&gt;:&lt;answer&gt;</c>.</summary>
    private const string TeamChoiceMode = "team:";

    /// <summary>
    /// Resolves a <see cref="PlanarTeamUse.EachMember"/> planar ability for a team of two or more players; false for
    /// every other stack object, which then resolves the ordinary way.
    /// </summary>
    private bool TryResolvePlanarAbilityForTeam(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        if (!_planechase || state.TurnTeams is null
            || entry.Resolution.Ability is not PlanarAbility { Team: PlanarTeamUse.EachMember } ability)
            return false;
        var members = PlanechaseRules.TeamOf(state, entry.Controller);
        if (members.Count < 2) return false;

        if (ability.Effects is [PlanechaseRules.ITeamChoice choice])
        {
            // Every member makes their choice before anything happens (CR 805.6).
            if (AskNextTeamChoice(state, entry, choice, members, runtime)) return true;
            choice.ApplyForTeam(state, entry, ChosenForTeam(entry), runtime);
            CompleteResolution(state, entry, runtime);
            return true;
        }

        foreach (var effect in ability.Effects)
        {
            switch (effect)
            {
                case CreateTokenEffect token:
                {
                    // "Create a token": each member creates theirs, all of them at the same time.
                    var count = token.Amount.Amount(state, entry.Resolution);
                    if (count <= 0) break;
                    var tokens = members.SelectMany(member => Enumerable.Repeat((token.TokenDefinitionId, member), count)).ToArray();
                    foreach (var created in runtime.CreateBattlefieldTokensTogether(tokens, token.Tapped))
                    {
                        // A creature token's definition name ends in " Token" ("Soldier Token"); the sentence says "token" once.
                        var name = state.Cards.GetDefinition(created.Id).Name;
                        if (name.EndsWith(" Token", StringComparison.Ordinal)) name = name[..^" Token".Length];
                        runtime.Log($"{state.Player(created.Controller).DisplayName} creates a {name} token.");
                    }
                    break;
                }
                case PlanechaseRules.DiscardHandEffect:
                {
                    // "Discard your hand": every member's hand, at the same time.
                    var hands = members.SelectMany(member => state.Zone(ZoneId.Of(ZoneKind.Hand, member)).Order).ToArray();
                    if (hands.Length > 0) runtime.DiscardCardsTogether(hands);
                    break;
                }
                default:
                    foreach (var member in members)
                        if (!state.Player(member).HasLost)
                            EffectExecutor.Execute(effect, new EffectContext(state, member, entry.Resolution, runtime));
                    break;
            }
        }
        CompleteResolution(state, entry, runtime);
        return true;
    }

    /// <summary>The team choices already made on this suspended ability, by player.</summary>
    private static IReadOnlyDictionary<PlayerId, string> ChosenForTeam(StackEntry entry) =>
        entry.Resolution.ChosenModes.Where(mode => mode.StartsWith(TeamChoiceMode, StringComparison.Ordinal))
            .Select(mode => mode[TeamChoiceMode.Length..].Split(':', 2))
            .ToDictionary(parts => new PlayerId(int.Parse(parts[0], CultureInfo.InvariantCulture)), parts => parts[1]);

    /// <summary>
    /// Asks the first member, in seat order, who has a choice left on this ability; true when a question is open (the
    /// ability waits on the stack), false when every member has chosen.
    /// </summary>
    private static bool AskNextTeamChoice(MatchState state, StackEntry entry, PlanechaseRules.ITeamChoice choice,
        IReadOnlyList<PlayerId> members, IEffectRuntime runtime)
    {
        var chosen = ChosenForTeam(entry);
        foreach (var member in members)
        {
            if (chosen.ContainsKey(member) || state.Player(member).HasLost) continue;
            var question = choice.TeamQuestion(state, runtime.NewDecisionId(), member, entry.Resolution);
            if (question is null) continue;
            entry.Resolution.SuspendForDecision(question.Id);
            runtime.CreateDecision(question);
            state.PushStack(entry);
            return true;
        }
        return false;
    }

    /// <summary>
    /// A team member's answer to a planar choice: recorded on the ability, then the next member is asked, or - once
    /// every member has chosen - the choices are carried out together and the ability finishes resolving.
    /// </summary>
    private void ContinueTeamChoice(MatchState state, StackEntry entry, PlanechaseRules.ITeamChoice choice, PlayerId member,
        string answer, IEffectRuntime runtime)
    {
        var modes = entry.Resolution.ChosenModes.Append(TeamChoiceMode + member.Value.ToString(CultureInfo.InvariantCulture) + ":" + answer).ToArray();
        var old = entry.Resolution;
        var resolution = new AbilityResolution(old.Id, old.Ability, old.Source, old.Controller, old.Targets, modes, old.StackTargets, old.PlayerTargets)
            { EventController = old.EventController };
        var resumed = new StackEntry(entry.Id, entry.SourceCard, entry.Ability, entry.Description, entry.Controller, resolution, entry.Kind)
            { Countered = entry.Countered };
        var members = PlanechaseRules.TeamOf(state, resumed.Controller);
        if (AskNextTeamChoice(state, resumed, choice, members, runtime)) return;
        choice.ApplyForTeam(state, resumed, ChosenForTeam(resumed), runtime);
        CompleteResolution(state, resumed, runtime);
    }

    /// <summary>
    /// A team choice whose current chooser left the game (CR 800.4a): their part ends with them, and the ability asks
    /// the next member or - when nobody is left to ask - carries out the choices made and finishes resolving.
    /// </summary>
    private void ContinueTeamChoiceWithout(MatchState state, StackEntry entry, PlanechaseRules.ITeamChoice choice, IEffectRuntime runtime)
    {
        var members = PlanechaseRules.TeamOf(state, entry.Controller);
        if (AskNextTeamChoice(state, entry, choice, members, runtime)) return;
        choice.ApplyForTeam(state, entry, ChosenForTeam(entry), runtime);
        CompleteResolution(state, entry, runtime);
    }

    /// <summary>Whether a planar choice question belongs to a team resolution (a member of a team of two or more).</summary>
    private static bool IsTeamPlanarChoice(MatchState state, StackEntry entry) =>
        state.TurnTeams is not null && entry.Resolution.Ability is PlanarAbility { Team: PlanarTeamUse.EachMember }
        && PlanechaseRules.TeamOf(state, entry.Controller).Count > 1;

    /// <summary>
    /// Whether a suspended planar ability is asking its team member by member: its team has two or more players, or
    /// a member already chose (the team may have shrunk since).
    /// </summary>
    private static bool IsTeamChoiceEntry(MatchState state, StackEntry entry) =>
        IsTeamPlanarChoice(state, entry) || ChosenForTeam(entry).Count > 0;
}
