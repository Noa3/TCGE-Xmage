// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Encore's "For each opponent, create a token that's a copy of this card that attacks that opponent this turn if able"
/// (CR 702.141a) wherever each attacking creature attacks a player of its own: under the attack multiple players option
/// (CR 802.3a) and with shared team turns (CR 805.10b, Two-Headed Giant). Each token carries the opponent it must attack
/// (<c>magic.attacks-player-if-able:&lt;turn&gt;:&lt;seat&gt;</c>), and a declaration is refused when such a token could attack that
/// player and does not.
/// </summary>
/// <remarks>
/// <para>
/// The requirement is about a specific player (CR 802.3a, 508.1d), so it is judged against that player alone. Commander
/// Legends release notes: "Each token must attack the appropriate player if able." A token that cannot attack at all (tapped,
/// say) does not attack; a token that could attack that player only by paying a cost need not pay it; a token an effect stops
/// from attacking that player may attack any player or planeswalker, or not attack. Attacking that player's planeswalker does
/// not satisfy it. "Each opponent" is every opponent still in the game - with teams, the players of the other team only
/// (CR 102.3), so a teammate gets no token; the release notes: "Opponents who have left the game aren't counted."
/// </para>
/// <para>
/// A duel keeps encore's original record (<see cref="GraveyardTokenCopyEffect.AttacksPrefix"/>: the token attacks if able)
/// and reads it as the same requirement about the one opponent: a declaration that sends the token at that player's
/// planeswalker while it could attack the player is refused (<see cref="MagicRules"/>' <c>EncoreDuelAttackError</c>).
/// </para>
/// </remarks>
internal static class EncoreAttacks
{
    internal const string Prefix = "magic.attacks-player-if-able:";

    internal static string Tag(int turn, PlayerId opponent) =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}{turn}:{opponent.Value}");

    /// <summary>The opponent this creature must attack this turn if able, or null.</summary>
    internal static PlayerId? RequiredOpponent(MatchState state, CardInstance creature)
    {
        var prefix = string.Create(CultureInfo.InvariantCulture, $"{Prefix}{state.TurnNumber}:");
        return creature.Tags.FirstOrDefault(tag => tag.StartsWith(prefix, StringComparison.Ordinal)) is { } tag
            && int.TryParse(tag[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
                ? new PlayerId(seat) : null;
    }
}

public sealed partial class MagicRules
{
    /// <summary>
    /// The creatures whose attack this player declares: their own, or - in a team's combat (CR 805.10a-b) - those of every
    /// attacking player of the team still in the game.
    /// </summary>
    private static IEnumerable<CardInstance> DeclaredAttackCandidates(MatchState state, PlayerId player) =>
        state.PhaseContext is MagicCombatContext { AttackingTeam: not null } combat
            ? state.Battlefields.Where(card => combat.OnAttackingSide(card.Controller) && !state.Player(card.Controller).HasLost)
            : state.CardsControlledBy(player);

    /// <summary>
    /// The creatures of this attacking player (or attacking team) that must attack a specific opponent this turn if able
    /// (encore), with that opponent - only those that could attack that player now without paying a cost (CR 508.1d, 802.3a).
    /// </summary>
    private List<(CardInstance Creature, PlayerId Opponent)> RequiredOpponentAttacks(MatchState state, PlayerId player)
    {
        var required = new List<(CardInstance, PlayerId)>();
        var defenders = MultiplayerDefenders(state, player);
        foreach (var creature in DeclaredAttackCandidates(state, player).OrderBy(card => card.Id.Value))
        {
            if (IsFaceDownObject(creature) || EncoreAttacks.RequiredOpponent(state, creature) is not { } opponent
                || !defenders.Contains(opponent) || !CanAttack(creature, state))
                continue;
            bool taxed;
            try { taxed = AttackTaxOf(state, opponent) is not null; }
            catch (OverflowException) { taxed = true; }
            if (taxed)
                continue;
            var alone = new DeclareAttackersAction { Player = player, Defender = opponent, Attackers = [creature.Id] };
            if (ValidateAttack(state, alone, requirements: false).Accepted)
                required.Add((creature, opponent));
        }
        return required;
    }

    /// <summary>
    /// Validation hook of <see cref="ValidateMultiplayerAttack"/> and <see cref="ValidateTeamAttack"/>: a creature that must
    /// attack a specific opponent this turn if able (encore, CR 702.141a / 802.3a / 805.10b) and could, attacks that player -
    /// not another player, not a planeswalker.
    /// </summary>
    private string? RequiredOpponentAttackError(MatchState state, DeclareAttackersAction attack, IReadOnlyDictionary<CardInstanceId, PlayerId> targets)
    {
        if (state.Player(attack.Player).HasLost)
            return null;
        var aimedAtPermanents = (attack.AttackedPermanents ?? []).Where(entry => entry is not null).Select(entry => entry.Attacker).ToHashSet();
        foreach (var (creature, opponent) in RequiredOpponentAttacks(state, attack.Player))
        {
            if (targets.TryGetValue(creature.Id, out var attacked) && attacked == opponent && !aimedAtPermanents.Contains(creature.Id))
                continue;
            return $"{state.Cards.GetDefinition(creature.Id).Name} attacks {opponent} this turn if able.";
        }
        return null;
    }

    /// <summary>
    /// Validation hook of the one-defender <see cref="ValidateAttack(MatchState, DeclareAttackersAction, bool)"/> (a duel): encore's
    /// token "attacks that opponent this turn if able" (CR 702.141a), so one declared at the opponent's planeswalker while it
    /// could attack the opponent instead is a declaration obeying fewer requirements than it could (CR 508.1d).
    /// </summary>
    private string? EncoreDuelAttackError(MatchState state, DeclareAttackersAction attack, PlayerId defender)
    {
        if (attack.AttackedPermanents is not { Count: > 0 } aimed)
            return null;
        foreach (var entry in aimed)
        {
            if (entry is null || state.Cards.TryGet(entry.Attacker) is not { } creature || !GraveyardTokenCopyEffect.MustAttack(state, creature))
                continue;
            var rest = aimed.Where(other => other is not null && other.Attacker != creature.Id).ToArray();
            var atThePlayer = attack with { AttackedPermanents = rest.Length > 0 ? rest : null };
            if (ValidateAttack(state, atThePlayer, requirements: false).Accepted)
                return $"{state.Cards.GetDefinition(creature.Id).Name} attacks {defender} this turn if able.";
        }
        return null;
    }

    /// <summary>
    /// CR 702.141a / 802.3a / 805.10b: the attack offers that send every creature that must attack a specific opponent at
    /// that player - those creatures alone (with any creature that attacks each combat if able), and with every other creature
    /// that can attack joining the first of them. Each passes the validator a hand-built declaration does.
    /// </summary>
    private IEnumerable<LegalAction> RequiredOpponentAttackOffers(MatchState state, PlayerId player)
    {
        var required = RequiredOpponentAttacks(state, player);
        if (required.Count == 0)
            yield break;
        var aimed = required.Select(entry => new AttackedPlayer(entry.Creature.Id, entry.Opponent)).ToList();
        var defenders = MultiplayerDefenders(state, player);
        foreach (var creature in DeclaredAttackCandidates(state, player).Where(card => CanAttack(card, state)).OrderBy(card => card.Id.Value))
        {
            if (aimed.Any(entry => entry.Attacker == creature.Id) || IsFaceDownObject(creature)
                || !RequiresAttackDeclaration(state, creature))
                continue;
            if (defenders.FirstOrDefault(defender => ValidateAttack(state,
                    new DeclareAttackersAction { Player = player, Defender = defender, Attackers = [creature.Id] }, requirements: false).Accepted,
                    PlayerId.None) is { IsValid: true } free)
                aimed.Add(new AttackedPlayer(creature.Id, free));
        }

        var least = new DeclareAttackersAction { Player = player, Attackers = aimed.Select(entry => entry.Attacker).ToArray(), AttackedPlayers = aimed.ToArray() };
        if (Validate(state, least).Accepted)
            yield return new LegalAction(least, $"Attack with the {aimed.Count} creatures that must attack");

        var joining = DeclaredAttackCandidates(state, player).Where(card => CanAttack(card, state) && aimed.All(entry => entry.Attacker != card.Id))
            .OrderBy(card => card.Id.Value).Select(card => new AttackedPlayer(card.Id, aimed[0].Player)).ToArray();
        if (joining.Length == 0)
            yield break;
        var all = new DeclareAttackersAction
        {
            Player = player, Attackers = [.. aimed.Select(entry => entry.Attacker), .. joining.Select(entry => entry.Attacker)],
            AttackedPlayers = [.. aimed, .. joining],
        };
        if (Validate(state, all).Accepted)
            yield return new LegalAction(all, $"Attack with the {aimed.Count} creatures that must attack and {joining.Length} more creatures");
    }
}
