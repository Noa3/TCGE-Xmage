// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// What a creature put onto the battlefield attacking attacks (CR 508.4): a defending player, or a planeswalker a
/// defending player controls (then <see cref="Planeswalker"/> is set and <see cref="Player"/> is its controller).
/// </summary>
internal readonly record struct AttackTarget(PlayerId Player, CardInstanceId? Planeswalker = null);

/// <summary>
/// Creatures put onto the battlefield attacking (CR 508.4, 506.3), under every combat this engine plays: a duel's one
/// defending player, a team combat (CR 805.10) and the attack multiple players option (CR 802), where each attacking
/// creature attacks its own player or planeswalker.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it attacks.</b> Ninjutsu and sneak name the target: the player or planeswalker the returned creature was
/// attacking (CR 702.49c, 702.190b). It is read from the combat as the cost is paid
/// (<see cref="AttackTargetOf"/>) and carried to the entering creature by a card tag, written only when it is not the
/// combat's defending player of record - so a duel, whose every creature attacks that player, records nothing new.
/// </para>
/// <para>
/// <b>When it does not attack (CR 508.4a, 506.3a-c).</b> The creature still enters, but is never an attacking creature,
/// when its controller is not an attacking player, when it is not a creature, when the player it would attack has left
/// the game, or when the planeswalker it would attack has left the battlefield, stopped being a planeswalker or is no
/// longer controlled by a defending player.
/// </para>
/// <para>
/// <b>How it is recorded.</b> The creature joins the combat's attackers. A planeswalker target is its entry in
/// <see cref="MagicCombatContext.AttackedPermanents"/>; a player other than the defending player of record makes the
/// attack one on several players (<see cref="MagicCombatContext.AttackedPlayers"/>, CR 802.3), with every current
/// attacker named, so blocks (CR 802.4a), damage and "defending player" (CR 802.2a) read it per creature.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>The tag prefix that carries a returned creature's attack target to the card that replaces it.</summary>
    internal const string EntryAttackTargetPrefix = "magic.enters-attacking:";

    /// <summary>The player and planeswalker this creature attacks in this combat (CR 506.3), as the combat records them.</summary>
    internal static AttackTarget AttackTargetOf(MagicCombatContext combat, CardInstanceId attacker) =>
        new(combat.DefenderOf(attacker),
            combat.AttackedPermanents is { } aimed && aimed.TryGetValue(attacker.Value, out var walker) ? new CardInstanceId(walker) : null);

    /// <summary>
    /// Records on a card the target a creature put onto the battlefield attacking will attack (CR 702.49c, 702.190b),
    /// under its own key (a ninjutsu activation's resolution, or a sneak cast): nothing when that target is the combat's
    /// defending player of record, which is what an entering creature attacks without a record.
    /// </summary>
    internal static void RecordEntryAttackTarget(MagicCombatContext combat, CardInstance card, string key, AttackTarget target)
    {
        card.Tags.RemoveWhere(tag => tag.StartsWith(EntryAttackTargetPrefix + key + ":", StringComparison.Ordinal));
        if (target.Planeswalker is null && target.Player == combat.DefendingPlayer)
            return;
        card.Tags.Add(string.Create(CultureInfo.InvariantCulture,
            $"{EntryAttackTargetPrefix}{key}:{target.Player.Value}:{target.Planeswalker?.Value ?? 0}"));
    }

    /// <summary>
    /// The target recorded under this key, or the combat's defending player of record when none was recorded; null
    /// outside combat. The record is removed from the card either way.
    /// </summary>
    internal static AttackTarget? TakeEntryAttackTarget(MagicCombatContext? combat, CardInstance card, string key)
    {
        var prefix = EntryAttackTargetPrefix + key + ":";
        var recorded = card.Tags.Where(tag => tag.StartsWith(prefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
        if (recorded.Length > 0) card.Tags.RemoveWhere(tag => tag.StartsWith(prefix, StringComparison.Ordinal));
        if (combat is null)
            return null;
        if (recorded.FirstOrDefault()?[prefix.Length..].Split(':') is [var seat, var walker]
            && int.TryParse(seat, NumberStyles.None, CultureInfo.InvariantCulture, out var player)
            && long.TryParse(walker, NumberStyles.None, CultureInfo.InvariantCulture, out var planeswalker))
            return new AttackTarget(new PlayerId(player), planeswalker > 0 ? new CardInstanceId(planeswalker) : null);
        return new AttackTarget(combat.DefendingPlayer);
    }

    /// <summary>
    /// The defending players of this combat (CR 506.2) still in the game, in APNAP order: the one defending player, a
    /// team combat's defending team (CR 805.10a), or every opponent under the attack multiple players option (CR 802.2).
    /// </summary>
    internal static IReadOnlyList<PlayerId> DefendingPlayersOf(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        IEnumerable<PlayerId> defenders = combat.DefendingTeam is { } team ? team.Select(seat => new PlayerId(seat))
            : AttacksMultiplePlayers(state) ? runtime.OpponentsOf(combat.AttackingPlayer)
            : [combat.DefendingPlayer];
        var living = defenders.Where(player => player.IsValid && state.TryGetPlayer(player, out var seat) && !seat.HasLost).ToHashSet();
        return TurnOrderFrom(state, state.ActivePlayer).Where(living.Contains).ToArray();
    }

    /// <summary>
    /// CR 508.4 / 508.4a / 506.3: makes a creature that was just put onto the battlefield an attacking creature attacking
    /// this target, or leaves it a creature that is never attacking. Returns whether it is attacking.
    /// </summary>
    internal static bool PutOntoBattlefieldAttacking(MatchState state, CardInstance creature, AttackTarget target, IEffectRuntime runtime)
    {
        if (state.PhaseContext is not MagicCombatContext combat || creature.Zone.Kind != ZoneKind.Battlefield
            || !combat.OnAttackingSide(creature.Controller) || !HasCurrentType(state, creature.Id, MagicCardTypes.Creature))
            return false;
        var defenders = DefendingPlayersOf(state, combat, runtime);
        var player = target.Player;
        if (target.Planeswalker is { } walker)
        {
            if (state.Cards.TryGet(walker) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } permanent
                || !HasCurrentType(state, walker, MagicCardTypes.Planeswalker) || !defenders.Contains(permanent.Controller))
                return false;
            player = permanent.Controller;
        }
        if (!defenders.Contains(player))
            return false;

        creature.IsAttacking = true;
        creature.HasBeenBlocked = false;
        creature.BlockedBy.Clear();
        creature.AttackingPlayer = combat.AttackingPlayer;
        if (!combat.Attackers.Contains(creature.Id)) combat.Attackers.Add(creature.Id);
        // CR 508.8: a combat whose declaration was empty keeps its declare blockers and combat damage steps once a creature was
        // put onto the battlefield attacking - also after that creature left (second review, N13).
        if (combat.NoAttackersDeclared) combat.EnteredAttackingAfterEmptyDeclaration = true;

        if (target.Planeswalker is { } aimed)
            (combat.AttackedPermanents ??= [])[creature.Id.Value] = aimed.Value;
        else
            combat.AttackedPermanents?.Remove(creature.Id.Value);

        if (combat.AttackedPlayers is null && player != combat.DefendingPlayer && combat.DefendingTeam is null)
        {
            // CR 802.3: the attack is now aimed at more than one player; every creature in it is named.
            combat.AttackedPlayers = combat.Attackers.Where(id => id != creature.Id)
                .ToDictionary(id => id.Value, id => combat.DefendingPlayer.Value);
        }
        if (combat.AttackedPlayers is not null || player != combat.DefendingPlayer)
            (combat.AttackedPlayers ??= [])[creature.Id.Value] = player.Value;
        return true;
    }
}

/// <summary>
/// CR 508.4: what a creature put onto the battlefield attacking attacks, when the effect that put it there does not say -
/// its controller chooses among the defending players and the planeswalkers they control, as it enters. With one candidate
/// (a duel without planeswalkers) there is nothing to choose and nothing is asked.
/// </summary>
/// <remarks>
/// <para>
/// The creature enters tapped and waits, marked with its candidates (<c>magic.attack-choice:&lt;resolution&gt;:&lt;list&gt;</c>), for
/// one question of its resolution (<see cref="ResolutionChoiceEffect"/>); the answer makes it attack the chosen player or
/// planeswalker (<see cref="MagicRules.PutOntoBattlefieldAttacking"/>, which applies CR 508.4a), and the next waiting creature
/// of the same resolution is asked about next. Nothing can happen between the entry and the answer, so the choice is the
/// one made "as it enters".
/// </para>
/// <para>
/// The candidates are fixed as the creature enters and travel with it, so the question stays the same question until it
/// is answered; an answer naming a player who has left the game since makes the creature enter without attacking (CR 508.4a).
/// </para>
/// </remarks>
internal static class EntryAttackChoice
{
    internal const string Prefix = "magic.attack-choice:";

    /// <summary>Each defending player, then the planeswalkers that player controls (by id), in APNAP order (CR 508.4).</summary>
    internal static IReadOnlyList<AttackTarget> Candidates(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        var candidates = new List<AttackTarget>();
        foreach (var player in MagicRules.DefendingPlayersOf(state, combat, runtime))
        {
            candidates.Add(new AttackTarget(player));
            foreach (var walker in state.Battlefields.Where(card => card.Controller == player && !card.IsFaceDown
                         && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Planeswalker)).OrderBy(card => card.Id.Value))
                candidates.Add(new AttackTarget(player, walker.Id));
        }
        return candidates;
    }

    /// <summary>Marks a creature that entered with a choice to make, under its resolution, with its candidates.</summary>
    internal static void Mark(CardInstance creature, AbilityResolution resolution, IReadOnlyList<AttackTarget> candidates) =>
        creature.Tags.Add(string.Create(CultureInfo.InvariantCulture, $"{Prefix}{resolution.Id.Value}:")
            + string.Join(",", candidates.Select(target => target.Planeswalker is { } walker
                ? string.Create(CultureInfo.InvariantCulture, $"w{walker.Value}")
                : string.Create(CultureInfo.InvariantCulture, $"p{target.Player.Value}"))));

    /// <summary>The first creature of this resolution (by id) still waiting for its choice, with its candidates.</summary>
    internal static (CardInstance Creature, AttackTarget[] Candidates)? Waiting(MatchState state, AbilityResolution resolution)
    {
        var prefix = string.Create(CultureInfo.InvariantCulture, $"{Prefix}{resolution.Id.Value}:");
        foreach (var card in state.Battlefields.OrderBy(card => card.Id.Value))
            if (card.Tags.FirstOrDefault(tag => tag.StartsWith(prefix, StringComparison.Ordinal)) is { } tag)
                return (card, Decode(state, tag[prefix.Length..]));
        return null;
    }

    private static AttackTarget[] Decode(MatchState state, string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(entry => entry[0] == 'w' && long.TryParse(entry[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var walker)
            ? new AttackTarget(state.Cards.TryGet(new CardInstanceId(walker))?.Controller ?? PlayerId.None, new CardInstanceId(walker))
            : int.TryParse(entry[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var seat) ? new AttackTarget(new PlayerId(seat))
            : new AttackTarget(PlayerId.None))
        .ToArray();

    /// <summary>The question's options: one per candidate of the first waiting creature (a player by name, a planeswalker by card).</summary>
    internal static DecisionOption[] Options(MatchState state, AbilityResolution resolution) =>
        Waiting(state, resolution) is not { } waiting ? []
            : waiting.Candidates.Select(target => target.Planeswalker is { } walker
                ? new DecisionOption(string.Create(CultureInfo.InvariantCulture, $"{waiting.Creature.Id.Value}:w:{walker.Value}"),
                    state.Cards.GetDefinition(walker).Name, walker)
                : new DecisionOption(string.Create(CultureInfo.InvariantCulture, $"{waiting.Creature.Id.Value}:p:{target.Player.Value}"),
                    state.TryGetPlayer(target.Player, out var player) ? player.DisplayName : target.Player.ToString()))
            .ToArray();

    /// <summary>Applies an answer: the creature stops waiting and attacks the chosen player or planeswalker (CR 508.4a applies).</summary>
    internal static void Apply(MatchState state, IEffectRuntime runtime, IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || option.Split(':') is not [var creatureId, var kind, var targetId]
            || !long.TryParse(creatureId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || state.Cards.TryGet(new CardInstanceId(id)) is not { } creature)
            return;
        creature.Tags.RemoveWhere(tag => tag.StartsWith(Prefix, StringComparison.Ordinal));
        AttackTarget? target = kind == "w" && long.TryParse(targetId, NumberStyles.None, CultureInfo.InvariantCulture, out var walker)
            ? new AttackTarget(state.Cards.TryGet(new CardInstanceId(walker))?.Controller ?? PlayerId.None, new CardInstanceId(walker))
            : kind == "p" && int.TryParse(targetId, NumberStyles.None, CultureInfo.InvariantCulture, out var seat) ? new AttackTarget(new PlayerId(seat))
            : null;
        if (target is { } aimed)
            MagicRules.PutOntoBattlefieldAttacking(state, creature, aimed, runtime);
    }
}

/// <summary>
/// The next question of a resolution whose creatures entered attacking with a choice to make (CR 508.4: one per creature):
/// asked through the resolution's own trailing <see cref="ResolutionChoiceEffect"/>, which validates and applies the answer.
/// </summary>
internal sealed class EntryAttackChoiceFollowUp(ResolutionChoiceEffect owner) : ResolutionChoiceEffect
{
    public override string Id => owner.Id + ":next";
    public override string Describe() => owner.Describe();
    internal override DecisionKind Kind => owner.Kind;
    internal override string Prompt(MatchState state, PlayerId controller) => owner.Prompt(state, controller);
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];
    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        owner.Options(state, resolution, chooser);
    internal override int MinSelections(int options) => owner.MinSelections(options);
    internal override int MaxSelections(int options) => owner.MaxSelections(options);
    internal override int MaxSelectionsFor(MatchState state, AbilityResolution resolution, int options) =>
        owner.MaxSelectionsFor(state, resolution, options);
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) =>
        owner.Apply(state, runtime, controller, selected);
}
