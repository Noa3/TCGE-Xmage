// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The attack multiple players option (CR 802) in a combat: which defending players have declared their blockers so far.
/// </summary>
public sealed partial class MagicCombatContext
{
    /// <summary>
    /// CR 802.4: the defending players who have declared their blockers in this declare blockers step, in the order they
    /// did, while the attack is aimed at more than one player. Null otherwise (a single defending player declares once).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<int>? BlockersDeclaredBy { get; set; }

    /// <summary>
    /// Whether this attack is aimed at more than one player under the attack multiple players option (CR 802.1): the
    /// declaration recorded a defending player per attacking creature and no team defends together (CR 805.10 is the
    /// shared team turns combat, not this one).
    /// </summary>
    internal bool IsSplitAttack => DefendingTeam is null && AttackedPlayers is not null;
}

/// <summary>
/// The attack multiple players option (CR 802), the option a free-for-all game uses (CR 806.2b) and a Team vs. Team game
/// uses by default (CR 808.3a): every game that began with more than two players and does not share team turns.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every opponent is a defending player (CR 802.2)</b>, so the combat opens without a chosen defending player and each
/// attacking creature attacks an opponent, or a planeswalker an opponent controls, named in the declaration (CR 802.3:
/// <see cref="DeclareAttackersAction.AttackedPlayers"/> and <see cref="DeclareAttackersAction.AttackedPermanents"/>).
/// Attacking a single player stays the ordinary declaration (CR 802.1): it is recorded exactly as before, with one
/// defending player and no per-creature map, and every reader of that combat sees what it saw before.
/// </para>
/// <para>
/// <b>An attack on several players</b> records the player each creature attacks (<see cref="MagicCombatContext.AttackedPlayers"/>)
/// and keeps the first of them in APNAP order as <see cref="MagicCombatContext.DefendingPlayer"/>. Restrictions and
/// requirements about a specific player are judged per player, the others over the whole attack (CR 802.3a); attack taxes
/// are added up per player (CR 508.1h); creatures in a band attack the same player (CR 802.3b). Each attacked player
/// declares their own blockers in APNAP order, blocking only creatures attacking them or their planeswalkers (CR 802.4,
/// 802.4a); combat damage is assigned in APNAP order (CR 802.5). "Defending player" in an ability of an attacking creature,
/// or of an ability about one, is the player that creature attacks (CR 802.2a; <see cref="DefendingPlayer.Of(EffectContext)"/>).
/// </para>
/// <para>
/// What the engine cannot read per attacking creature yet is refused when the match is admitted (<see cref="MagicMultiplayerAttackCardGate"/>).
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>
    /// Whether this match plays the attack multiple players option (CR 802): it began with more than two players
    /// (CR 800.1) and its teams do not share their turns (CR 805.10 has its own combat).
    /// </summary>
    internal static bool AttacksMultiplePlayers(MatchState state) => state.TurnTeams is null && state.Players.Count > 2;

    /// <summary>The defending players of an attack under CR 802.2: every opponent still in the game, in APNAP order.</summary>
    private IReadOnlyList<PlayerId> MultiplayerDefenders(MatchState state, PlayerId attacker)
    {
        var opponents = DefendingPlayers(state, attacker).ToHashSet();
        return TurnOrderFrom(state, state.ActivePlayer).Where(opponents.Contains).ToArray();
    }

    /// <summary>Whether a declaration under CR 802 names its targets per creature (a player or a planeswalker for some attacker).</summary>
    private static bool NamesTargetsPerCreature(DeclareAttackersAction attack) =>
        attack.AttackedPlayers is { Count: > 0 } || attack.AttackedPermanents is { Count: > 0 };

    /// <summary>
    /// Which player each declared creature attacks under CR 802.3, or a refusal: named per creature, by the planeswalker
    /// it attacks (whose controller is then the player it attacks), by the declaration's defender, or - when the
    /// declaration names nobody at all, as a driver of the one-defender declaration does - the defender that
    /// declaration always fell back to.
    /// </summary>
    private string? MultiplayerAttackTargets(MatchState state, DeclareAttackersAction attack,
        out Dictionary<CardInstanceId, PlayerId> targets)
    {
        targets = new Dictionary<CardInstanceId, PlayerId>();
        var declared = attack.Attackers.ToHashSet();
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
            // An unknown permanent stays with the creature's other target; the planeswalker check refuses it there.
            if (state.Cards.TryGet(entry.Permanent) is not { } permanent)
                continue;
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
            else if (attack.AttackedPlayers is not { Count: > 0 })
                targets[id] = VerteidigerOhneNennung(state, attack.Player);
            else
                return "Name the defending player each attacking creature attacks.";
        }

        var defenders = MultiplayerDefenders(state, attack.Player);
        var stranger = attack.Defender.IsValid && !defenders.Contains(attack.Defender) ? attack.Defender
            : targets.Values.FirstOrDefault(player => !defenders.Contains(player), PlayerId.None);
        return stranger.IsValid || targets.Values.Any(player => !player.IsValid)
            ? $"Seat {stranger} is not a player {attack.Player} may attack."
            : null;
    }

    /// <summary>
    /// CR 802.3 / 802.3a / 508.1: an attack declaration under the attack multiple players option. Each creature is
    /// checked against the player it attacks (restrictions and requirements about that player, CR 802.3a, and the
    /// planeswalkers it may attack); "can't attack alone" and "attacks each combat if able" are judged over the whole
    /// attack; the attack taxes of every attacked player are added up (CR 508.1h).
    /// </summary>
    private ActionResult ValidateMultiplayerAttack(MatchState state, DeclareAttackersAction attack, MagicCombatContext combat)
    {
        // The whole declaration first: what the split per player below drops is never validated (MagicRules.AttackDeclarationStructure.cs).
        if (AttackDeclarationStructureRefusal(attack) is { } structureError)
            return ActionResult.Rejected(structureError);
        if (MultiplayerAttackTargets(state, attack, out var targets) is { } targetError)
            return ActionResult.Rejected(targetError);

        // CR 802.3b / 702.22d: all creatures in an attacking band attack the same player. Every band now holds only declared
        // attackers, so after this check each band lies inside exactly one part below, which judges its banding.
        foreach (var band in attack.AttackBands ?? [])
            if (band.Select(member => targets[member]).Distinct().Count() > 1)
                return ActionResult.Rejected("Creatures in a band can't attack different players.");

        var genericCost = 0;
        foreach (var group in attack.Attackers.GroupBy(id => targets[id]))
        {
            var members = group.ToHashSet();
            var part = attack with
            {
                Defender = group.Key,
                Attackers = group.ToArray(),
                AttackBands = attack.AttackBands?.Where(band => band is not null && band.All(members.Contains)).ToArray() is { Length: > 0 } bands
                    ? bands : null,
                AttackedPermanents = attack.AttackedPermanents?.Where(entry => entry is not null && members.Contains(entry.Attacker)).ToArray() is { Length: > 0 } aimed
                    ? aimed : null,
                AttackedPlayers = null,
                ChosenPayment = Array.Empty<(string, int)>(),
            };
            var checkedPart = ValidateAttack(state, part, requirements: false);
            if (!checkedPart.Accepted)
                return checkedPart;
            try
            {
                if (AttackTaxOf(state, group.Key) is { } tax)
                    genericCost = checked(genericCost + checked(tax.PerCreature * members.Count));
            }
            catch (OverflowException)
            {
                return ActionResult.Rejected("The total attack cost exceeds the supported mana amount.");
            }
        }

        // An empty declaration still names a defender a player may attack, or none.
        if (attack.Attackers.Count == 0 && attack.Defender.IsValid && !MultiplayerDefenders(state, attack.Player).Contains(attack.Defender))
            return ActionResult.Rejected($"Seat {attack.Defender} is not a player {attack.Player} may attack.");

        // CR 506.5 / 802.3a: "can't attack alone" is not about a specific player, so the whole attack is judged.
        if (attack.Attackers.Count == 1 && state.Cards.Get(attack.Attackers[0]) is { } lone
            && state.Cards.GetDefinition(lone.Id) is var loneDefinition
            && (!IsFaceDownObject(lone) && AloneRestriction.CantAttackAlone(loneDefinition) || CannotAttackAlone(state, lone, loneDefinition)))
            return ActionResult.Rejected($"{(IsFaceDownObject(lone) ? "The face-down creature" : loneDefinition.Name)} can't attack alone.");

        // CR 508.1d / 802.3a: a creature that "attacks each combat if able" must attack when it could attack some
        // defending player without a cost (no player is required to pay a cost to obey a requirement).
        if (!state.Player(combat.AttackingPlayer).HasLost)
        {
            var declared = attack.Attackers.ToHashSet();
            foreach (var creature in state.Battlefields)
            {
                if (creature.Controller != attack.Player || declared.Contains(creature.Id) || IsFaceDownObject(creature)
                    || !CanAttack(creature, state)
                    || !RequiresAttackDeclaration(state, creature))
                    continue;
                foreach (var defender in MultiplayerDefenders(state, attack.Player))
                {
                    bool taxed;
                    try { taxed = AttackTaxOf(state, defender) is not null; }
                    catch (OverflowException) { taxed = true; }
                    if (taxed)
                        continue;
                    var alone = attack with
                    {
                        Defender = defender, Attackers = [creature.Id], AttackBands = null, AttackedPermanents = null,
                        AttackedPlayers = null, ChosenPayment = Array.Empty<(string, int)>(),
                    };
                    if (ValidateAttack(state, alone, requirements: false).Accepted)
                        return ActionResult.Rejected($"{state.Cards.GetDefinition(creature.Id).Name} attacks each combat if able.");
                }
            }
        }

        // CR 701.15b / 802.3a: a goaded attacker must attack a player other than each goader if able.
        if (GoadTargetRequirementError(state, attack, targets, MultiplayerDefenders(state, attack.Player)) is { } goadError)
            return ActionResult.Rejected(goadError);

        // CR 702.141a / 802.3a: each encore token attacks its own opponent if able (MagicRules.EncoreAttacks.cs).
        if (RequiredOpponentAttackError(state, attack, targets) is { } requiredOpponent)
            return ActionResult.Rejected(requiredOpponent);

        return ValidateChosenAttackPayment(state, attack, genericCost);
    }

    /// <summary>
    /// The players a validated declaration attacks under CR 802 (null outside the option or for a team's attack): the
    /// defending player of record - the only one, or the first in APNAP order - and, when the attack is aimed at more
    /// than one player, the player of every creature.
    /// </summary>
    private (PlayerId Defender, Dictionary<CardInstanceId, PlayerId>? Split)? MultiplayerAttackOf(MatchState state,
        MagicCombatContext combat, DeclareAttackersAction action)
    {
        if (combat.AttackingTeam is not null || !AttacksMultiplePlayers(state) || action.Attackers.Count == 0
            || MultiplayerAttackTargets(state, action, out var targets) is not null)
            return null;
        var attacked = targets.Values.ToHashSet();
        var first = TurnOrderFrom(state, state.ActivePlayer).First(attacked.Contains);
        return (first, attacked.Count > 1 ? targets : null);
    }

    /// <summary>The generic mana an attack on several players costs: the sum of every attacked player's tax (CR 508.1h).</summary>
    private static int MultiplayerAttackTax(MatchState state, Dictionary<CardInstanceId, PlayerId> split)
    {
        var due = 0;
        foreach (var group in split.GroupBy(pair => pair.Value))
            if (AttackTaxOf(state, group.Key) is { } tax)
                due = checked(due + tax.CostFor(group.Select(pair => state.Cards.Get(pair.Key)).ToList()));
        return due;
    }

    /// <summary>Records the player each creature of an attack on several players attacks (CR 802.3).</summary>
    private static void RecordMultiplayerAttack(MagicCombatContext declared, Dictionary<CardInstanceId, PlayerId>? split)
    {
        if (split is not null)
            declared.AttackedPlayers = split.ToDictionary(pair => pair.Key.Value, pair => pair.Value.Value);
    }

    /// <summary>
    /// CR 802.4: the defending player who declares blockers next while an attack is aimed at several players - the
    /// first player in APNAP order who is being attacked (directly or through a planeswalker), is still in the game and
    /// has not declared yet; none once every such player has declared.
    /// </summary>
    private static PlayerId NextSplitBlockDeclarer(MatchState state, MagicCombatContext combat)
    {
        var attacked = combat.Attackers.Select(combat.DefenderOf).ToHashSet();
        foreach (var player in TurnOrderFrom(state, state.ActivePlayer))
        {
            if (!attacked.Contains(player) || combat.BlockersDeclaredBy?.Contains(player.Value) == true
                || !state.TryGetPlayer(player, out var seat) || seat.HasLost)
                continue;
            return player;
        }
        return PlayerId.None;
    }

    /// <summary>
    /// The attackers a defending player's blockers may block (CR 802.4a): in an attack on several players only the
    /// creatures attacking that player or a planeswalker they control; otherwise every attacker.
    /// </summary>
    private static IReadOnlyList<CardInstanceId> AttackersFacing(MagicCombatContext combat, PlayerId defender) =>
        combat.IsSplitAttack ? combat.Attackers.Where(id => combat.DefenderOf(id) == defender).ToList() : combat.Attackers;

    /// <summary>
    /// After a defending player declared blockers in an attack on several players (CR 802.4): the next attacked player
    /// in APNAP order declares, and once the last one has, the step goes on as after any declaration.
    /// </summary>
    private void ContinueSplitBlocks(MatchState state, MagicCombatContext combat, PlayerId declarer, IEffectRuntime runtime)
    {
        (combat.BlockersDeclaredBy ??= []).Add(declarer.Value);
        var next = NextSplitBlockDeclarer(state, combat);
        if (!next.IsValid)
        {
            DeclareBlockersDone(state, runtime);
            return;
        }
        state.PriorityPlayer = next;
        state.PriorityChainStart = next;
        state.PriorityPassedTwice = false;
        runtime.Emit(new PriorityReceivedEvent(next));
    }

    /// <summary>
    /// CR 802.5 / 101.4 with 702.22j-k: who assigns the next combat damage in an attack on several players. The
    /// attacking player assigns first; then each defending player in APNAP order assigns what is theirs to assign - an
    /// attacking creature's damage a creature of theirs with banding blocks, and the damage of a blocking creature of
    /// theirs that blocks several attackers.
    /// </summary>
    private static (PlayerId Player, BlockerDamageChoice? Blocker) NextSplitDamageAssignmentTurn(MatchState state, MagicCombatContext combat)
    {
        var attackingPlayer = combat.AttackingPlayer;
        if (!combat.UsesStrikeDamage) return (attackingPlayer, null);
        var defenderChoices = new HashSet<PlayerId>();
        foreach (var id in combat.Attackers)
        {
            if (combat.StrikeAssignments.Any(saved => saved.Attacker == id)) continue;
            if (!DefenderChoosesAttackerDamage(state, combat, state.Cards.Get(id))) return (attackingPlayer, null);
            defenderChoices.Add(combat.DefenderOf(id));
        }

        var blockerChoices = WaitingBlockerDamageChoices(state, combat).ToList();
        if (blockerChoices.FirstOrDefault(choice => choice.Player == attackingPlayer) is { } own)
            return (attackingPlayer, own);
        foreach (var player in TurnOrderFrom(state, state.ActivePlayer))
        {
            if (defenderChoices.Contains(player)) return (player, null);
            if (blockerChoices.FirstOrDefault(choice => choice.Player == player) is { } choice) return (player, choice);
        }
        return (attackingPlayer, null);
    }

    /// <summary>
    /// CR 506.4 in an attack on several players: a blocking creature whose controller changes stops blocking even when
    /// the new controller is another attacked player - it blocks for the player its attackers attack (CR 802.4a).
    /// </summary>
    private static bool LeftItsDefendersBlock(MagicCombatContext combat, CardInstance blocker) =>
        combat.IsSplitAttack && blocker.BlockedBy.Count > 0 && blocker.BlockedBy.Any(attacker => combat.DefenderOf(attacker) != blocker.Controller);

    /// <summary>
    /// CR 802.2: with the attack multiple players option the combat opens without a chosen defending player. With one
    /// opponent left that opponent is the defending player, as before.
    /// </summary>
    private static bool OpensWithoutChosenDefender(MatchState state, int livingDefenders) =>
        AttacksMultiplePlayers(state) && livingDefenders > 1;

    /// <summary>Whether this combat opened under CR 802.2 without a chosen defending player.</summary>
    private static bool OpenedWithoutDefender(MatchState state, MagicCombatContext combat) =>
        AttacksMultiplePlayers(state) && combat.DefendingTeam is null && !combat.DefendingPlayer.IsValid;

    /// <summary>
    /// Snapshot hook of <see cref="TryValidateSnapshotDecisions"/>: a saved attack on several players (CR 802.3) names at
    /// least two players of this game other than the attacking player, and its record of block declarations (CR 802.4)
    /// exists only from the declare blockers step on and names distinct attacked players.
    /// </summary>
    private static bool TryValidateSplitAttackSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        if (string.IsNullOrEmpty(state.PhaseContextJson) || state.TurnTeams is not null) return true;
        JsonDocument document;
        try { document = JsonDocument.Parse(state.PhaseContextJson); }
        catch (JsonException) { return true; } // Leave legacy phase parsing behavior unchanged.
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object) return true;
            var fields = document.RootElement.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!fields.Contains(nameof(MagicCombatContext.BlockersDeclaredBy)) && !fields.Contains(nameof(MagicCombatContext.AttackedPlayers)))
                return true;
            error = "The snapshot contains an invalid attack on several players.";
            if (state.Phase != nameof(MagicPhase.Combat)) return false;
            MagicCombatContext? combat;
            try { combat = document.RootElement.Deserialize<MagicCombatContext>(PhaseContextJson); }
            catch (JsonException) { return false; }
            if (combat is null || combat.DefendingTeam is not null || combat.AttackingTeam is not null) return false;
            var seats = state.Players.Select(player => player.Id).ToHashSet();
            // Creatures put onto the battlefield attacking (CR 508.4) can make an attack split after it was declared; the
            // defending player of record still counts as one of the attacked players then.
            if (combat.AttackedPlayers is { } aimed && (aimed.Values.Append(combat.DefendingPlayer.Value).Distinct().Count() < 2
                    || aimed.Values.Any(seat => !seats.Contains(seat) || seat == combat.AttackingPlayer.Value)))
                return false;
            if (combat.BlockersDeclaredBy is { } declared && (combat.AttackedPlayers is null
                    || combat.Current is CombatStep.None or CombatStep.DeclareAttackers or CombatStep.BeforeBlockersPriority
                        or CombatStep.ChooseDefendingPlayer or CombatStep.BeginningOfCombatPriority
                    || declared.Distinct().Count() != declared.Count || declared.Any(seat => !combat.AttackedPlayers.ContainsValue(seat))))
                return false;
            error = null;
            return true;
        }
    }

    /// <summary>
    /// CR 802.1 / 802.3: the attack offers that go beyond one defending player - for each defending player whose life the
    /// eligible creatures with the most power can take, those creatures attack that player and every other eligible
    /// creature attacks one other defending player. Every offer passes the validator a hand-built declaration does.
    /// </summary>
    private IEnumerable<LegalAction> MultiplayerAttackOffers(MatchState state, PlayerId player)
    {
        var defenders = MultiplayerDefenders(state, player);
        if (defenders.Count < 2)
            yield break;
        var eligible = new Dictionary<PlayerId, HashSet<CardInstanceId>>();
        var candidates = state.CardsControlledBy(player).Where(card => CanAttack(card, state)).OrderBy(card => card.Id.Value).ToList();
        if (candidates.Count < 2)
            yield break;
        foreach (var defender in defenders)
            eligible[defender] = candidates.Where(card => ValidateAttack(state,
                new DeclareAttackersAction { Player = player, Defender = defender, Attackers = [card.Id] }, requirements: false).Accepted)
                .Select(card => card.Id).ToHashSet();

        foreach (var first in defenders)
        {
            var life = state.Player(first).Life;
            var strongest = candidates.Where(card => eligible[first].Contains(card.Id))
                .OrderByDescending(card => Math.Max(0, PowerOf(state, card))).ThenBy(card => card.Id.Value).ToList();
            var lethal = new List<CardInstanceId>();
            var power = 0L;
            foreach (var card in strongest)
            {
                if (power >= life && life > 0) break;
                var cardPower = Math.Max(0, PowerOf(state, card));
                if (cardPower == 0) break;
                lethal.Add(card.Id);
                power += cardPower;
            }
            if (lethal.Count == 0 || power < life)
                continue;
            foreach (var second in defenders)
            {
                if (second == first) continue;
                var rest = candidates.Where(card => !lethal.Contains(card.Id) && eligible[second].Contains(card.Id)).Select(card => card.Id).ToList();
                if (rest.Count == 0) continue;
                var attack = new DeclareAttackersAction
                {
                    Player = player,
                    Attackers = [.. lethal, .. rest],
                    AttackedPlayers = [.. lethal.Select(id => new AttackedPlayer(id, first)), .. rest.Select(id => new AttackedPlayer(id, second))],
                };
                if (Validate(state, attack).Accepted)
                    yield return new LegalAction(attack, $"Attack seat {first} with {lethal.Count} creatures and seat {second} with {rest.Count} creatures");
            }
        }
    }
}
