// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Combat with the shared team turns option (CR 805.10): the active team attacks as a group, each
/// attacking creature attacks one defending player (or a planeswalker one controls), the defending team
/// blocks as a group.
/// </summary>
public sealed partial class MagicCombatContext
{
    /// <summary>CR 805.10a: every player on the active team is an attacking player. Null outside shared team turns.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? AttackingTeam { get; set; }

    /// <summary>CR 805.10a: every player on the nonactive team is a defending player. Null outside shared team turns.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? DefendingTeam { get; set; }

    /// <summary>
    /// CR 805.10b: attacker card id to the defending player it attacks, when the team's attack named more
    /// than one; an attacker not listed attacks <see cref="DefendingPlayer"/>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<long, int>? AttackedPlayers { get; set; }

    /// <summary>Whether this player is an attacking player in this combat (CR 506.2, 805.10a).</summary>
    internal bool OnAttackingSide(PlayerId player) => player == AttackingPlayer || AttackingTeam?.Contains(player.Value) == true;

    /// <summary>Whether this player is a defending player in this combat (CR 506.2, 805.10a), or one an attack on several players attacks (CR 802.3).</summary>
    internal bool OnDefendingSide(PlayerId player) => player == DefendingPlayer || DefendingTeam?.Contains(player.Value) == true
        || AttackedPlayers?.ContainsValue(player.Value) == true;

    /// <summary>
    /// The defending player this attacking creature attacks - the player CR 805.10e calls "the defending
    /// player" for it. Without shared team turns that is the combat's one defending player.
    /// </summary>
    internal PlayerId DefenderOf(CardInstanceId attacker) =>
        AttackedPlayers is { } map && map.TryGetValue(attacker.Value, out var seat) ? new PlayerId(seat) : DefendingPlayer;
}

public sealed partial class MagicRules
{
    /// <summary>
    /// Marks a new combat as the active team's (CR 805.10a) when teams share turns. The defending team's
    /// first seat still in the game - its primary player (CR 805.2) - declares the team's blocks.
    /// </summary>
    /// <returns>True when the combat is a team combat.</returns>
    private static bool OpenTeamCombat(MatchState state, MagicCombatContext combat)
    {
        if (state.TurnTeams is null || state.TurnTeamOf(state.ActivePlayer) is not { } attacking)
            return false;
        var defending = state.TurnTeams.FirstOrDefault(team => !ReferenceEquals(team, attacking));
        if (defending is null)
            return false;
        combat.AttackingTeam = attacking.Select(player => player.Value).ToList();
        combat.DefendingTeam = defending.Select(player => player.Value).ToList();
        combat.DefendingPlayer = FirstLivingMember(state, defending) is { IsValid: true } primary ? primary : defending[0];
        return true;
    }

    /// <summary>The beginning of a team combat: no defending player is chosen (CR 805.10a), priority opens.</summary>
    private static void OpenTeamBeginningOfCombat(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        combat.Current = CombatStep.BeginningOfCombatPriority;
        var recipient = AttackDeclarationPlayer(state, combat);
        state.PriorityPlayer = state.PriorityChainStart = recipient;
        state.PriorityPassedTwice = false;
        if (recipient.IsValid) runtime.Emit(new PhasePriorityStartsEvent(recipient));
    }

    /// <summary>The defending players of a team combat who are still in the game, in seat order.</summary>
    private static IReadOnlyList<PlayerId> LivingDefenders(MatchState state, MagicCombatContext combat) =>
        (combat.DefendingTeam ?? [combat.DefendingPlayer.Value]).Select(id => new PlayerId(id))
            .Where(player => state.TryGetPlayer(player, out var seat) && !seat.HasLost).ToArray();

    /// <summary>
    /// The player who makes a team's combat declaration (CR 805.2): the team's first seat still in the
    /// game; the recorded seat when nobody of the team is left (that declaration must then be empty).
    /// </summary>
    private static PlayerId TeamDeclarationPlayer(MatchState state, List<int> team, PlayerId recorded)
    {
        foreach (var id in team)
            if (state.TryGetPlayer(new PlayerId(id), out var seat) && !seat.HasLost)
                return seat.Id;
        return recorded;
    }

    /// <summary>
    /// Which defending player each declared creature attacks (CR 805.10b), or a refusal: named per creature,
    /// by the planeswalker it attacks, by the declaration's defender, or the only defending player left.
    /// </summary>
    private static string? TeamAttackTargets(MatchState state, DeclareAttackersAction attack, MagicCombatContext combat,
        out Dictionary<CardInstanceId, PlayerId> targets)
    {
        targets = new Dictionary<CardInstanceId, PlayerId>();
        var declared = attack.Attackers.ToHashSet();
        var living = LivingDefenders(state, combat);
        foreach (var entry in attack.AttackedPlayers ?? [])
        {
            if (entry is null || !declared.Contains(entry.Attacker) || !targets.TryAdd(entry.Attacker, entry.Player))
                return "Each attacked player must name a different declared attacker.";
        }

        foreach (var entry in attack.AttackedPermanents ?? [])
        {
            // A null entry or one for an undeclared creature would be dropped by the split and never validated.
            if (entry is null || !declared.Contains(entry.Attacker))
                return "Each attacked planeswalker must name a different declared attacker.";
            if (state.Cards.TryGet(entry.Permanent) is not { } permanent)
                continue;
            // CR 805.10b: the creature attacks the planeswalker, which a defending player controls.
            if (targets.TryGetValue(entry.Attacker, out var named) && named != permanent.Controller)
                return "A creature that attacks a planeswalker attacks the player who controls it.";
            targets[entry.Attacker] = permanent.Controller;
        }

        foreach (var id in attack.Attackers)
        {
            if (targets.ContainsKey(id))
                continue;
            if (attack.Defender.IsValid)
                targets[id] = attack.Defender;
            else if (living.Count == 1)
                targets[id] = living[0];
            else
                return "Name the defending player each attacking creature attacks.";
        }

        if (attack.Defender.IsValid && !living.Contains(attack.Defender)
            || targets.Values.Any(player => !living.Contains(player)))
            return "A creature can attack only a player on the defending team.";
        return null;
    }

    /// <summary>
    /// CR 805.10b / 508.1: the active team's one combined attack. Each creature is checked against the
    /// player it attacks; "can't attack alone" and "attacks each combat if able" are judged over the
    /// whole team's attack.
    /// </summary>
    private ActionResult ValidateTeamAttack(MatchState state, DeclareAttackersAction attack, MagicCombatContext combat)
    {
        if (attack.AttackBands is { Count: > 0 })
            return ActionResult.Rejected("Attack bands are not supported with shared team turns.");
        // The whole declaration first: what the split per player below drops is never validated (MagicRules.AttackDeclarationStructure.cs).
        if (AttackDeclarationStructureRefusal(attack) is { } structureError)
            return ActionResult.Rejected(structureError);
        if (TeamAttackTargets(state, attack, combat, out var targets) is { } targetError)
            return ActionResult.Rejected(targetError);

        foreach (var group in attack.Attackers.GroupBy(id => targets[id]))
        {
            try
            {
                if (AttackTaxOf(state, group.Key) is not null)
                    return ActionResult.Rejected("Paying to attack is not supported with shared team turns.");
            }
            catch (OverflowException)
            {
                return ActionResult.Rejected("Paying to attack is not supported with shared team turns.");
            }

            var members = group.ToHashSet();
            var part = attack with
            {
                Defender = group.Key,
                Attackers = group.ToArray(),
                AttackedPermanents = attack.AttackedPermanents?.Where(entry => members.Contains(entry.Attacker)).ToArray() is { Length: > 0 } aimed
                    ? aimed : null,
                AttackedPlayers = null,
                ChosenPayment = Array.Empty<(string, int)>(),
            };
            var checkedPart = ValidateAttack(state, part, requirements: false);
            if (!checkedPart.Accepted)
                return checkedPart;
        }

        // CR 506.5: "can't attack alone" - the only creature in the team's whole attack.
        if (attack.Attackers.Count == 1 && state.Cards.Get(attack.Attackers[0]) is { } lone
            && state.Cards.GetDefinition(lone.Id) is var loneDefinition
            && (!IsFaceDownObject(lone) && AloneRestriction.CantAttackAlone(loneDefinition) || CannotAttackAlone(state, lone, loneDefinition)))
            return ActionResult.Rejected($"{(IsFaceDownObject(lone) ? "The face-down creature" : loneDefinition.Name)} can't attack alone.");

        // CR 508.1d: a creature of the team that "attacks each combat if able" must be in the attack when
        // adding it (to any defending player) would be legal.
        var declared = attack.Attackers.ToHashSet();
        foreach (var creature in state.Battlefields)
        {
            if (declared.Contains(creature.Id) || !combat.OnAttackingSide(creature.Controller)
                || state.Player(creature.Controller).HasLost || IsFaceDownObject(creature) || !CanAttack(creature, state)
                || !RequiresAttackDeclaration(state, creature))
                continue;
            foreach (var defender in LivingDefenders(state, combat))
            {
                var wider = attack with
                {
                    Defender = defender, Attackers = [creature.Id], AttackedPermanents = null, AttackedPlayers = null,
                    ChosenPayment = Array.Empty<(string, int)>(),
                };
                if (ValidateAttack(state, wider, requirements: false).Accepted)
                    return ActionResult.Rejected($"{state.Cards.GetDefinition(creature.Id).Name} attacks each combat if able.");
            }
        }

        // CR 701.15b / 805.10b: a goaded attacker must attack a player other than each goader if able.
        if (GoadTargetRequirementError(state, attack, targets, LivingDefenders(state, combat)) is { } goadError)
            return ActionResult.Rejected(goadError);

        // CR 702.141a / 805.10b: each encore token attacks its own opponent if able (MagicRules.EncoreAttacks.cs).
        if (RequiredOpponentAttackError(state, attack, targets) is { } requiredOpponent)
            return ActionResult.Rejected(requiredOpponent);

        return ValidateChosenAttackPayment(state, attack, 0);
    }

    /// <summary>Records the defending player of each attacker of a team's attack in the new combat.</summary>
    private static void RecordTeamAttack(MatchState state, MagicCombatContext declared, MagicCombatContext previous,
        DeclareAttackersAction action)
    {
        if (previous.AttackingTeam is null)
            return;
        declared.AttackingTeam = previous.AttackingTeam;
        declared.DefendingTeam = previous.DefendingTeam;
        declared.DefendingPlayer = previous.DefendingPlayer;
        if (TeamAttackTargets(state, action, previous, out var targets) is null && targets.Count > 0)
            declared.AttackedPlayers = targets.ToDictionary(pair => pair.Key.Value, pair => pair.Value.Value);
    }

    /// <summary>
    /// The team's attack offers (CR 805.10b): no attack; each eligible creature of the team alone against
    /// each defending player; every eligible creature against one defending player; each player's
    /// creatures against one defending player; and, with two defending players, the attack split across
    /// both. Every offer passes the same validator a hand-built declaration does.
    /// </summary>
    private IEnumerable<LegalAction> TeamAttackOffers(MatchState state, PlayerId player, MagicCombatContext combat)
    {
        var empty = new DeclareAttackersAction { Player = player };
        if (Validate(state, empty).Accepted)
            yield return new LegalAction(empty, "Attack with no creatures");

        var defenders = LivingDefenders(state, combat);
        var candidates = state.Battlefields
            .Where(card => combat.OnAttackingSide(card.Controller) && !state.Player(card.Controller).HasLost && CanAttack(card, state))
            .OrderBy(card => card.Id.Value).ToList();
        if (candidates.Count == 0 || defenders.Count == 0)
            yield break;

        foreach (var defender in defenders)
        {
            var eligible = new List<CardInstanceId>();
            foreach (var card in candidates)
            {
                var single = new DeclareAttackersAction { Player = player, Defender = defender, Attackers = [card.Id] };
                if (Validate(state, single).Accepted)
                {
                    eligible.Add(card.Id);
                    var name = IsFaceDownObject(card) ? "Face-down creature" : state.Cards.GetDefinition(card.Id).Name;
                    yield return new LegalAction(single, $"{name} attacks seat {defender}");
                }
                else if (ValidateAttack(state, single, requirements: false).Accepted)
                    eligible.Add(card.Id);
            }

            if (eligible.Count > 1)
            {
                var all = new DeclareAttackersAction { Player = player, Defender = defender, Attackers = eligible.ToArray() };
                if (Validate(state, all).Accepted)
                    yield return new LegalAction(all, $"Attack seat {defender} with {eligible.Count} creatures");

                foreach (var member in eligible.Select(id => state.Cards.Get(id).Controller).Distinct())
                {
                    var own = eligible.Where(id => state.Cards.Get(id).Controller == member).ToArray();
                    if (own.Length == eligible.Count || own.Length < 2) continue;
                    var byMember = new DeclareAttackersAction { Player = player, Defender = defender, Attackers = own };
                    if (Validate(state, byMember).Accepted)
                        yield return new LegalAction(byMember, $"Attack seat {defender} with the {own.Length} creatures of seat {member}");
                }
            }

            foreach (var offer in PlaneswalkerAttackOffers(state, player, defender, eligible, $" (seat {defender})"))
                yield return offer;
        }

        // CR 805.10b: one combined attack may attack both defending players.
        if (defenders.Count == 2 && candidates.Count > 1)
        {
            var halves = candidates.Select((card, index) => (card.Id, Defender: defenders[index % 2])).ToArray();
            var split = new DeclareAttackersAction
            {
                Player = player,
                Attackers = halves.Select(entry => entry.Id).ToArray(),
                AttackedPlayers = halves.Select(entry => new AttackedPlayer(entry.Id, entry.Defender)).ToArray(),
            };
            if (Validate(state, split).Accepted)
                yield return new LegalAction(split,
                    $"Attack seat {defenders[0]} and seat {defenders[1]} with {candidates.Count} creatures");
        }
    }

    /// <summary>Whether a creature of this player may be put into the team's block (CR 805.10d).</summary>
    private static bool OnBlockingSide(MatchState state, MagicCombatContext combat, PlayerId controller, PlayerId declarer) =>
        combat.DefendingTeam is null
            ? controller == declarer
            : combat.OnDefendingSide(controller) && state.TryGetPlayer(controller, out var seat) && !seat.HasLost;

    /// <summary>The landwalk check's "defending player" for this attacker (CR 702.14c, 805.10e).</summary>
    internal static PlayerId LandwalkDefender(MatchState state, CardInstance attacker, CardInstance blocker) =>
        state.PhaseContext is MagicCombatContext { DefendingTeam: not null } combat ? combat.DefenderOf(attacker.Id) : blocker.Controller;
}
