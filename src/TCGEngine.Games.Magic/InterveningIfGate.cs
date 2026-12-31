// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An intervening "if" clause at the start of a trigger body (CR 603.4): "When ~ enters, if you control another Elf, create
/// ...". The ability triggers only while the condition holds (TriggerEngine.Satisfied) and is removed without resolving when
/// it no longer holds as it would resolve (MagicRules.ResolveTop); the gate itself performs nothing. A condition is either
/// about the visible game (StaticCreatureGrants.ReadCondition) or about this turn's history the rules record
/// (MagicRules.ReadTurnCondition: deaths and life gained this turn).
/// </summary>
internal sealed partial class InterveningIfGate : EffectComponent
{
    private readonly Func<MagicRules, MatchState, CardInstance, bool> _holds;

    private InterveningIfGate(string condition, Func<MagicRules, MatchState, CardInstance, bool> holds)
    {
        Condition = condition;
        _holds = holds;
    }

    internal string Condition { get; }
    public override string Id => "intervening-if:" + Condition;
    public override string Describe() => "if " + Condition;

    /// <summary>The gate for a printed condition, or null when the condition is not read.</summary>
    internal static InterveningIfGate? Read(string condition, string cardName) =>
        ReadHolds(condition, cardName) is { } holds ? new InterveningIfGate(condition, holds) : null;

    private static Func<MagicRules, MatchState, CardInstance, bool>? ReadHolds(string condition, string cardName)
    {
        // Ephara, God of the Polis: the creature entries of the turn before this one (a resource turn fact).
        if (condition == "you had another creature enter the battlefield under your control last turn"
            && ReadResourceTurnCondition(condition) is { } lastTurn) return (_, state, source) => lastTurn(state, source);
        if (StaticCreatureGrants.ReadCondition(condition, cardName) is { } holds) return (_, state, source) => holds(state, source);
        // "if it was a creature" on a leaves-the-battlefield trigger (Weatherseed Totem): the
        // permanent's type as it left, stamped before the zone change (CR 603.10a).
        if (condition == "it was a creature") return (_, _, source) => !source.Tags.Contains(EnduringReturn.DiedAsNoncreatureTag);
        var named = cardName.Length > 0 ? condition.Replace(cardName, "~", StringComparison.Ordinal) : condition;
        if (cardName.Contains(',') && cardName[..cardName.IndexOf(',')] is { Length: > 0 } shortName)
            named = named.Replace(shortName, "~", StringComparison.Ordinal);
        if (MagicRules.ReadTurnCondition(named) is { } turn) return turn;
        if (ReadGameCondition(named, cardName) is { } game) return game;
        // "A and B" / "A or B": both halves read ("if you cast it from your hand and there are five or more other creatures").
        // "you control a Giant or a Wizard" / "you control a Human creature and a non-Human creature": the second
        // half shares the first's subject ("you control ..."), so it is read with that prefix restored.
        foreach (var (joint, all) in new[] { (" and ", true), (" or ", false) })
        {
            var at = condition.IndexOf(joint, StringComparison.Ordinal);
            while (at > 0)
            {
                var leftText = condition[..at];
                var rightText = condition[(at + joint.Length)..];
                var left = ReadHolds(leftText, cardName);
                var right = ReadHolds(rightText, cardName)
                    ?? (SharedPrefix(leftText, rightText) is { } prefixed ? ReadHolds(prefixed, cardName) : null);
                if (left is not null && right is not null)
                    return all ? (rules, state, source) => left(rules, state, source) && right(rules, state, source)
                        : (rules, state, source) => left(rules, state, source) || right(rules, state, source);
                at = condition.IndexOf(joint, at + 1, StringComparison.Ordinal);
            }
        }
        return null;
    }

    private static string? SharedPrefix(string left, string right)
    {
        foreach (var prefix in new[] { "you control ", "you don't control ", "an opponent controls ", "your opponents control ",
                     "you have ", "there are ", "there is " })
            if (left.StartsWith(prefix, StringComparison.Ordinal) && !right.StartsWith(prefix, StringComparison.Ordinal))
                return prefix + right;
        return null;
    }

    /// <summary>The only player with strictly more life than every other living player, or null on a tie.</summary>
    internal static PlayerId? UniqueMostLifePlayer(MatchState state)
    {
        PlayerId? best = null;
        var bestLife = int.MinValue;
        var tied = false;
        foreach (var player in state.Players)
        {
            if (player.HasLost) continue;
            if (player.Life > bestLife) { bestLife = player.Life; best = player.Id; tied = false; }
            else if (player.Life == bestLife) tied = true;
        }
        return tied ? null : best;
    }

    private static int? Count(string word) => word switch
    {
        "one" or "a" or "an" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8,
        "nine" => 9, "ten" => 10, "eleven" => 11, "twelve" => 12, "thirteen" => 13, "fourteen" => 14,
        "fifteen" => 15, "sixteen" => 16, "seventeen" => 17, "eighteen" => 18, "nineteen" => 19, "twenty" => 20,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 1000 ? n : null,
    };

    [GeneratedRegex(@"\Aan opponent controls (?:at least (?<n>\w+) more|more) (?<kind>.+?) than you\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentControlsMore();

    [GeneratedRegex(@"\A(?<who>an opponent controls|your opponents control) (?:(?<n>\w+) or more|at least (?<n>\w+)) (?<kind>.+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentControlsAtLeast();

    [GeneratedRegex(@"\Ayou have (?<n>\w+) or more (?<kind>(?:.+? )?cards in your graveyard)\z", RegexOptions.CultureInvariant)]
    private static partial Regex YouHaveAtLeast();

    [GeneratedRegex(@"\A(?:there are no|you have no) (?<what>.+?) cards? (?:in your hand|in hand)(?: not named (?<excluded>.+))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex NoCardsInHand();

    [GeneratedRegex(@"\Athere is a(?:n)? (?<what>.+?) card in your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex CardInGraveyard();

    [GeneratedRegex(@"\A(?<who>an opponent|you) (?:has|have) (?<n>\w+) or more poison counters\z", RegexOptions.CultureInvariant)]
    private static partial Regex PoisonAtLeast();

    [GeneratedRegex(@"\Acreatures you control have total (?<stat>power|toughness) (?<n>\w+) or greater\z", RegexOptions.CultureInvariant)]
    private static partial Regex TotalStatAtLeast();

    [GeneratedRegex(@"\A(?:you control|there are) (?:(?<n>\w+) or more|at least (?<n>\w+)) (?<kind>.+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AtLeast();

    [GeneratedRegex(@"\Ayou control no (?<kind>.+?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlNo();

    [GeneratedRegex(@"\Ayou have (?<n>\d+) or more life\z", RegexOptions.CultureInvariant)]
    private static partial Regex LifeAtLeast();

    [GeneratedRegex(@"\A(?<n>\w+) or more creatures died this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex DeathsAtLeast();

    /// <summary>Whether the player's designated commander (CR 903.3) is on the battlefield under their control.</summary>
    internal static bool ControlsCommander(MatchState state, PlayerId player)
    {
        if (!state.TryGetPlayer(player, out _)) return false;
        // "your commander" is either of two (CR 702.124d).
        return CommanderManaIdentity.CommanderCards(state, player).Any(id =>
            state.Cards.TryGet(new CardInstanceId(id)) is { Zone.Kind: ZoneKind.Battlefield, Controller: var controller } && controller == player);
    }

    /// <summary>
    /// Visible-game conditions the static reader does not know: comparisons with an opponent's lands, "you control N or more
    /// X" / "you control no X" (ForEachCount), "you have N or more life", the designations, the source being tapped.
    /// </summary>
    private static Func<MagicRules, MatchState, CardInstance, bool>? ReadGameCondition(string condition, string cardName)
    {
        // Dungeon completion (CR 702.151): "you have not completed Tomb of Annihilation" and the positive forms
        // (the positive completed forms are also StaticCreatureGrants conditions, tried first by ReadHolds).
        if (condition.StartsWith("you have not completed ", StringComparison.Ordinal)
            && DungeonRules.KindByName(condition["you have not completed ".Length..]) is { } notCompleted)
            return (_, state, source) => !DungeonRules.HasCompleted(state.Player(source.Controller), notCompleted);
        if (condition is "you've completed a dungeon" or "you have completed a dungeon")
            return (_, state, source) => DungeonRules.HasCompleted(state.Player(source.Controller), null);
        if ((condition.StartsWith("you've completed ", StringComparison.Ordinal)
                ? condition["you've completed ".Length..]
                : condition.StartsWith("you have completed ", StringComparison.Ordinal)
                ? condition["you have completed ".Length..] : null) is { } dungeonName
            && DungeonRules.KindByName(dungeonName) is { } completed)
            return (_, state, source) => DungeonRules.HasCompleted(state.Player(source.Controller), completed);
        switch (condition)
        {
            // Coven (CR 702.160): three or more creatures with different powers.
            case "you control three or more creatures with different powers":
                return (_, state, source) => CovenTrigger.Holds(state, source.Controller);
            // Rubblebelt Braggart: the source itself is not suspected.
            case "it's not suspected":
                return (_, _, source) => !Suspect.IsSuspected(source);
            // Frantic Scapegoat: the source itself is suspected (name substituted to "~").
            case "~ is suspected":
                return (_, _, source) => Suspect.IsSuspected(source);
            case "you're the monarch" or "you are the monarch":
                return (_, state, source) => state.Player(source.Controller).Resources[RoyalDesignations.Monarch] == 1;
            case "an opponent is the monarch":
                return (_, state, source) => state.Players.Any(player => player.Id != source.Controller && !player.HasLost
                    && player.Resources[RoyalDesignations.Monarch] == 1);
            case "you have the initiative":
                return (_, state, source) => state.Player(source.Controller).Resources[RoyalDesignations.Initiative] == 1;
            case "you have max speed":
                return (_, state, source) => SpeedRules.HasMaxSpeed(state, source.Controller);
            case "~ is tapped":
                return (_, _, source) => source.Zone.Kind == ZoneKind.Battlefield && source.IsTapped;
            case "~ is untapped":
                return (_, _, source) => source.Zone.Kind == ZoneKind.Battlefield && !source.IsTapped;
            case "it's your turn":
                return (_, state, source) => state.IsActivePlayer(source.Controller);
            case "it's not your turn":
                return (_, state, source) => !state.IsActivePlayer(source.Controller);
            case "it's night":
                return (_, state, _) => DayNight.Of(state) == DayNight.Night;
            case "it's day":
                return (_, state, _) => DayNight.Of(state) == DayNight.Day;
            case "you weren't the starting player":
                return (_, state, source) => state.TurnOrder.Count > 0 && state.TurnOrder[0] != source.Controller;
            case "you have no cards in hand":
                return (_, state, source) => state.Zone(ZoneId.Of(ZoneKind.Hand, source.Controller)).Order.Count == 0;
            case "an opponent has no cards in hand":
                return (_, state, source) => state.Players.Any(player => player.Id != source.Controller && !player.HasLost
                    && state.Zone(ZoneId.Of(ZoneKind.Hand, player.Id)).Order.Count == 0);
            case "you control your commander":
                return (_, state, source) => ControlsCommander(state, source.Controller);
            case "an opponent has more life than you":
                return (_, state, source) => state.Players.Any(player => player.Id != source.Controller && !player.HasLost
                    && player.Life > state.Player(source.Controller).Life);
            case "you have less life than an opponent":
                goto case "an opponent has more life than you";
            // CR 601.2: the spells this player cast this turn (SpellCastCounts).
            case "you've cast a noncreature spell this turn" or "you cast a noncreature spell this turn":
                return (_, state, source) => SpellCastCounts.OfPlayer(state, source.Controller, true, state.TurnNumber) > 0;
            case "you've cast a spell this turn":
                return (_, state, source) => SpellCastCounts.OfPlayer(state, source.Controller, false, state.TurnNumber) > 0;
            case "there is no monarch":
                return (_, state, _) => state.Players.All(player => player.Resources[RoyalDesignations.Monarch] != 1);
            case "a player has more life than each other player":
                return (_, state, _) => state.Players.Where(player => !player.HasLost).Select(player => player.Life).OrderByDescending(life => life)
                    .Take(2).ToArray() is var top && (top.Length == 1 || top.Length > 1 && top[0] > top[1]);
            case "you have more life than each opponent":
                return (_, state, source) => state.Players.Where(player => player.Id != source.Controller && !player.HasLost)
                    .All(player => player.Life < state.Player(source.Controller).Life);
        }
        // Hideaway payoff conditions (state only): "creatures you control have total power 10 or
        // greater", "a library has twenty or fewer cards in it", "each player has no cards in hand".
        if (TotalStatAtLeast().Match(condition) is { Success: true } totalStat
            && Count(totalStat.Groups["n"].Value) is { } statFloor)
        {
            var power = totalStat.Groups["stat"].Value == "power";
            return (_, state, source) => state.Battlefields
                .Where(card => card.Controller == source.Controller && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
                .Sum(card => power ? MagicRules.PowerOf(state, card) : MagicRules.ToughnessOf(state, card)) >= statFloor;
        }
        if (LibraryAtMost().Match(condition) is { Success: true } library
            && Count(library.Groups["n"].Value) is { } libraryLimit)
            return (_, state, _) => state.Players.Any(player => !player.HasLost
                && state.Zone(ZoneId.Of(ZoneKind.Library, player.Id)).Order.Count <= libraryLimit);
        if (condition is "each player has no cards in hand" or "every player has no cards in hand")
            return (_, state, _) => state.Players.All(player => player.HasLost
                || state.Zone(ZoneId.Of(ZoneKind.Hand, player.Id)).Order.Count == 0);
        // Ascend (CR 702.131): "you have the city's blessing" / "an opponent has the city's blessing".
        if (condition == "you have the city's blessing")
            return (_, state, source) => CityBlessing.Has(state, source.Controller);
        if (condition == "an opponent has the city's blessing")
            return (_, state, source) => state.OpponentsOf(source.Controller).Any(player => !player.HasLost && CityBlessing.Has(state, player.Id));
        // "an opponent has more cards in hand than you" (Joined Researchers' prepared granter).
        if (condition == "an opponent has more cards in hand than you")
            return (_, state, source) => state.OpponentsOf(source.Controller).Any(player => !player.HasLost
                && state.Zone(ZoneId.Of(ZoneKind.Hand, player.Id)).Order.Count
                    > state.Zone(ZoneId.Of(ZoneKind.Hand, source.Controller)).Order.Count);
        // "there are three or more creature cards in your graveyard" (Grave Researcher's granter).
        if (CreatureCardsInGraveyard().Match(condition) is { Success: true } creatureYard
            && Count(creatureYard.Groups["n"].Value) is { } creatureFloor)
            return (_, state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order
                .Count(id => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)) >= creatureFloor;
        // "there are ten or more creature cards total in all graveyards" (Avatar of Woe).
        if (CreatureCardsInAllGraveyards().Match(condition) is { Success: true } allYards
            && Count(allYards.Groups["n"].Value) is { } allYardFloor)
            return (_, state, _) => state.Players.Sum(player => state.Zone(ZoneId.Of(ZoneKind.Graveyard, player.Id)).Order
                .Count(id => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))) >= allYardFloor;
        // "you control another creature with power 4 or greater": one more than the source itself counts.
        if (condition.StartsWith("you control another ", StringComparison.Ordinal)
            && ForEachCount.ReadNumberOf("other " + condition["you control another ".Length..] + "s you control", cardName) is { } others)
            return (_, state, source) => others(state, source) >= 1;
        if (OpponentControlsMore().Match(condition) is { Success: true } more
            && ForEachCount.ReadNumberOf(more.Groups["kind"].Value + " you control", cardName) is not null
            && (ForEachCount.SingularSubject(more.Groups["kind"].Value) is { } singular
                ? PermanentSubject.Read(singular) : null) is { } moreTest)
        {
            var kind = more.Groups["kind"].Value;
            var mine = ForEachCount.ReadNumberOf(kind + " you control", cardName)!;
            var delta = more.Groups["n"].Success ? Count(more.Groups["n"].Value) ?? 1 : 1;
            return (_, state, source) => state.Players.Where(player => player.Id != source.Controller && !player.HasLost)
                .Any(player => state.Battlefields.Count(permanent => permanent.Controller == player.Id
                    && moreTest(state, permanent, player.Id)) >= mine(state, source) + delta);
        }
        if (OpponentControlsAtLeast().Match(condition) is { Success: true } opponents
            && Count(opponents.Groups["n"].Value) is { } opponentFloor
            && ForEachCount.SingularSubject(opponents.Groups["kind"].Value) is { } opponentSingular
            && PermanentSubject.Read(opponentSingular) is { } opponentTest)
        {
            var combined = opponents.Groups["who"].Value == "your opponents control";
            return (_, state, source) =>
            {
                if (combined)
                    return state.Players.Where(player => player.Id != source.Controller && !player.HasLost)
                        .Sum(player => state.Battlefields.Count(permanent => permanent.Controller == player.Id
                            && opponentTest(state, permanent, player.Id))) >= opponentFloor;
                return state.Players.Where(player => player.Id != source.Controller && !player.HasLost)
                    .Any(player => state.Battlefields.Count(permanent => permanent.Controller == player.Id
                        && opponentTest(state, permanent, player.Id)) >= opponentFloor);
            };
        }
        if ((AtLeast().Match(condition) is { Success: true } atLeast ? atLeast : YouHaveAtLeast().Match(condition)) is { Success: true } least
            && Count(least.Groups["n"].Value) is { } minimum
            && ForEachCount.ReadNumberOf(least.Groups["kind"].Value + (condition.StartsWith("you control", StringComparison.Ordinal) ? " you control" : ""),
                cardName) is { } counted)
            return (_, state, source) => counted(state, source) >= minimum;
        if (ControlNo().Match(condition) is { Success: true } none
            && ForEachCount.ReadNumberOf(none.Groups["kind"].Value + " you control", cardName) is { } controlled)
            return (_, state, source) => controlled(state, source) == 0;
        if (LifeAtLeast().Match(condition) is { Success: true } life && Count(life.Groups["n"].Value) is { } floor)
            return (_, state, source) => state.Player(source.Controller).Life >= floor;
        if (PoisonAtLeast().Match(condition) is { Success: true } poison && Count(poison.Groups["n"].Value) is { } poisonFloor)
        {
            var opponent = poison.Groups["who"].Value == "an opponent";
            return (_, state, source) => (opponent
                ? state.Players.Where(player => player.Id != source.Controller && !player.HasLost)
                : state.Players.Where(player => player.Id == source.Controller))
                .Any(player => PoisonDamage.PoisonOf(state, player.Id) >= poisonFloor);
        }
        if (NoCardsInHand().Match(condition) is { Success: true } emptyHand)
        {
            var kind = emptyHand.Groups["what"].Value;
            if (ForEachCount.CardKind(kind) is not { } cardTest) return null;
            var excluded = emptyHand.Groups["excluded"].Success ? emptyHand.Groups["excluded"].Value : null;
            return (_, state, source) => state.Zone(ZoneId.Of(ZoneKind.Hand, source.Controller)).Order.All(id =>
                (excluded is not null && string.Equals(state.Cards.GetDefinition(id).Name, excluded, StringComparison.Ordinal))
                || !cardTest(state.Cards.GetDefinition(id)));
        }
        if (CardInGraveyard().Match(condition) is { Success: true } yardCard
            && ForEachCount.CardKind(yardCard.Groups["what"].Value) is { } yardTest)
            return (_, state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order
                .Any(id => yardTest(state.Cards.GetDefinition(id)));
        if (DeathsAtLeast().Match(condition) is { Success: true } deaths && Count(deaths.Groups["n"].Value) is { } died)
            return (rules, _, _) => rules.CreatureDeathsThisTurn >= died;
        return null;
    }

    /// <summary>
    /// A condition about the visible game only (no turn history, which the rules instance records): for activation
    /// conditions, which are checked without the rules (ActivateOnlyIfCondition).
    /// </summary>
    internal static Func<MatchState, CardInstance, bool>? ReadStateCondition(string condition, string cardName)
    {
        // Turn facts recorded on the players' resources (attack declarations, life lost) are visible
        // state even though they mention "this turn" (Hideaway payoffs: Windbrisk Heights, Spinerock Knoll).
        if (ReadResourceTurnCondition(condition) is { } resource) return resource;
        // "as long as it was cast" (The Tarrasque): a lasting fact of the permanent, recorded as a tag on arrival (CR 400.7, 601.2i).
        if (condition is "it was cast" or "you cast it" or "~ was cast" or "you cast ~" or "you cast him" or "you cast her")
            return (_, source) => source.Tags.Contains(MagicRules.WasCastTag);
        return condition.Contains("this turn", StringComparison.Ordinal) || ReadHolds(condition, cardName) is not { } holds
            ? null : (state, source) => holds(null!, state, source);
    }

    /// <summary>Life lost this turn as recorded on the player's resources (see MagicRules.OnLifeLost).</summary>
    internal const string LifeLostTurnKey = "magic.turn-life-lost-total";

    /// <summary>How many separate life-gain events a player has had this turn ("for the first time each turn").</summary>
    internal const string LifeGainEventsKey = "magic.turn-life-gain-events";

    /// <summary>How many separate life-loss events a player has had this turn ("for the first time each turn").</summary>
    internal const string LifeLostEventsKey = "magic.turn-life-lost-events";

    /// <summary>How many creatures have entered the battlefield under a player's control this turn.</summary>
    internal const string CreatureEntriesTurnKey = "magic.turn-creature-entries";

    /// <summary>The creature entries of the turn before this one, copied when the turn facts are cleared (Ephara, God of the Polis).</summary>
    internal const string LastTurnCreatureEntriesKey = "magic.last-turn-creature-entries";

    /// <summary>Tag on a permanent: the turn it last entered the battlefield as a creature.</summary>
    internal const string EnteredAsCreatureTurnPrefix = "magic.entered-as-creature-turn:";

    private static bool EnteredAsCreatureOnTurn(CardInstance card, int turn) =>
        card.Tags.Contains(EnteredAsCreatureTurnPrefix + turn.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>How many Mounts and Vehicles have entered the battlefield under a player's control this turn.</summary>
    internal const string MountVehicleEntriesTurnKey = "magic.turn-mount-vehicle-entries";

    /// <summary>Creatures that died this turn, mirrored on every player's resources (snapshot-safe,
    /// read by Scavenging Ghoul's corpse counters; the rules-instance count decides gates).</summary>
    internal const string CreatureDeathCountKey = "magic.turn-creature-death-count";

    /// <summary>Nontoken creatures that died this turn, mirrored on every player's resources.</summary>
    internal const string NontokenCreatureDeathCountKey = "magic.turn-nontoken-creature-death-count";

    /// <summary>Creatures of one subtype that died this turn, mirrored on every player's resources.</summary>
    internal const string DeathSubtypePrefix = "magic.turn-creature-death-subtype:";

    /// <summary>Cards drawn this turn, mirrored from the rules-instance count
    /// (MagicRules.CollectSecondDrawTriggers) so state-only effects can read them
    /// ("for each card you've drawn this turn", Fists of Flame).</summary>
    internal const string CardsDrawnTurnKey = "magic.turn-cards-drawn";

    /// <summary>Turn-bound mark stamped on a creature when it enters the battlefield this turn.</summary>
    internal const string EnteredThisTurnKind = "magic.entered-this-turn";

    private static Func<MatchState, CardInstance, bool>? ReadResourceTurnCondition(string condition)
    {
        // Saddled Rimestag: "you had another creature enter the battlefield under your control this turn"
        // (the source's own entry this turn does not count as the other creature).
        if (condition == "you had another creature enter the battlefield under your control this turn")
            return (state, source) => state.Player(source.Controller).Resources[CreatureEntriesTurnKey]
                - (source.TurnBound.Any(mark => mark.Kind == EnteredThisTurnKind
                    && mark.ExpiresOnTurn == state.TurnNumber) ? 1 : 0) >= 1;
        // Ephara, God of the Polis: "you had another creature enter the battlefield under your control last turn": the entries of
        // the turn before, less the source's own entry if it entered as a creature then (it is not "another").
        if (condition == "you had another creature enter the battlefield under your control last turn")
            return (state, source) => state.Player(source.Controller).Resources[LastTurnCreatureEntriesKey]
                - (EnteredAsCreatureOnTurn(source, state.TurnNumber - 1) ? 1 : 0) >= 1;
        if (condition == "you attacked with a creature this turn")
            return (state, source) => RaidAltCast.AttackedThisTurn(state, source.Controller);
        if (DrawnThisTurn().Match(condition) is { Success: true } drawn && Count(drawn.Groups["n"].Value) is { } cards)
            return (state, source) => state.Player(source.Controller).Resources[CardsDrawnTurnKey] >= cards;
        if (AttackedWith().Match(condition) is { Success: true } attacked
            && Count(attacked.Groups["n"].Value) is { } attackers)
            return (state, source) => state.Battlefields.Count(card => card.Controller == source.Controller
                && card.TurnBound.Any(effect => effect.Kind == AttackedThisTurnCondition.Kind
                    && effect.ExpiresOnTurn == state.TurnNumber)) >= attackers;
        if (DealtDamage().Match(condition) is { Success: true } dealt
            && Count(dealt.Groups["n"].Value) is { } damage)
            return (state, source) => state.Players.Any(player => player.Id != source.Controller && !player.HasLost
                && state.Player(player.Id).Resources[LifeLostTurnKey] >= damage);
        return null;
    }

    [GeneratedRegex(@"\Ayou attacked with (?<n>\w+) or more creatures this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttackedWith();

    [GeneratedRegex(@"\Ayou've drawn (?<n>\w+) or more cards this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex DrawnThisTurn();

    [GeneratedRegex(@"\Aa library has (?<n>\w+) or fewer cards in it\z", RegexOptions.CultureInvariant)]
    private static partial Regex LibraryAtMost();

    [GeneratedRegex(@"\Athere are (?<n>\w+) or more creature cards in your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreatureCardsInGraveyard();

    [GeneratedRegex(@"\Athere are (?<n>\w+) or more creature cards total in all graveyards?\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreatureCardsInAllGraveyards();

    [GeneratedRegex(@"\Aan opponent was dealt (?<n>\w+) or more damage this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex DealtDamage();

    /// <summary>Whether the condition holds for this source (its last known object when it left the battlefield).</summary>
    internal bool Holds(MagicRules rules, MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source) is { } card && _holds(rules, state, card);

    public override void Resolve(EffectContext context) { }
}

public sealed partial class MagicRules
{
    private const string CreatureDeathsKey = "magic.turn-creature-deaths";
    private const string LifeGainedPrefix = "magic.turn-life-gained:";
    private long _creatureDeathsThisTurn;
    private readonly Dictionary<PlayerId, long> _lifeGainedThisTurn = new();
    private const string LifeLostPrefix = "magic.turn-life-lost:";
    private readonly Dictionary<PlayerId, long> _lifeLostThisTurn = new();

    /// <summary>CR 120.3: every life loss, damage included, recorded for "lost life this turn".</summary>
    public void OnLifeLost(MatchState state, PlayerId player, int amount, IEffectRuntime runtime)
    {
        if (amount <= 0) return;
        _lifeLostThisTurn[player] = _lifeLostThisTurn.GetValueOrDefault(player) + amount;
        state.Player(player).Resources.Add(InterveningIfGate.LifeLostTurnKey, amount);
        state.Player(player).Resources.Add(InterveningIfGate.LifeLostEventsKey, 1);
        var witness = new EventController(player, CardInstanceId.None);
        void Wait(TriggerEngine.Pending pending)
        {
            _waitingTriggers.Add(EventAmount.With(pending.Ability.Conditions.Count == 0 ? pending : pending with { EventController = witness }, amount));
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLifeLost, $"{player} lost {amount} life.", controller: player,
                     include: (definition, ability) => ExactTriggerFallback.SupportsLifeLoss(definition, ability, LifeLossWho.You)))
            Wait(pending);
        foreach (var opponent in state.OpponentsOf(player).Select(opponent => opponent.Id).ToArray())
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLifeLost, $"{player} lost {amount} life.", controller: opponent,
                         include: (definition, ability) => ExactTriggerFallback.SupportsLifeLoss(definition, ability, LifeLossWho.Opponent)))
                Wait(pending);
        foreach (var seat in state.Players.Where(seat => !seat.HasLost).Select(seat => seat.Id).ToArray())
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLifeLost, $"{player} lost {amount} life.", controller: seat,
                         include: (definition, ability) => ExactTriggerFallback.SupportsLifeLoss(definition, ability, LifeLossWho.Any)))
                Wait(pending);
    }

    internal long LifeLostThisTurn(PlayerId player) => _lifeLostThisTurn.GetValueOrDefault(player);

    internal long LifeGainedThisTurn(PlayerId player) => _lifeGainedThisTurn.GetValueOrDefault(player);

    [GeneratedRegex(@"\A\{(?<c>[WUBRG])\} was spent to cast (?:~|it|this spell|this creature)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SpentColor();

    [GeneratedRegex(@"\Amana from a Treasure was spent to cast (?:~|it|this spell|this creature)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SpentTreasure();

    [GeneratedRegex(@"\Ayou(?:'ve)? gained (?<n>\d+) or more life this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex GainedAtLeast();

    [GeneratedRegex(@"\A(?<who>a player|an opponent|you) (?:has |have )?lost (?<n>\d+) or more life this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex LostAtLeast();

    // "an opponent cast two or more spells this turn" (Ertai's Scorn).
    [GeneratedRegex(@"\A(?<who>a player|an opponent|you) cast (?<n>\w+) or more spells this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex CastAtLeast();

    /// <summary>A condition about this turn's history: "a creature died this turn", "you gained [N or more] life this turn".</summary>
    internal static Func<MagicRules, MatchState, CardInstance, bool>? ReadTurnCondition(string condition)
    {
        switch (condition)
        {
            case "a creature died this turn":
                return (rules, _, _) => rules._creatureDeathsThisTurn > 0;
            case "~ dealt damage to an opponent this turn":
                return (rules, _, source) => rules._dealtDamageToOpponent.Contains(source.Id);
            case "an opponent lost life this turn" or "an opponent has lost life this turn" or "a player other than you lost life this turn":
                return (rules, state, source) => state.Players.Any(player => player.Id != source.Controller && rules.LifeLostThisTurn(player.Id) > 0);
            case "you lost life this turn" or "you've lost life this turn":
                return (rules, _, source) => rules.LifeLostThisTurn(source.Controller) > 0;
            case "you gained life this turn" or "you've gained life this turn":
                return (rules, _, source) => rules._lifeGainedThisTurn.GetValueOrDefault(source.Controller) > 0;
            case "a card left your graveyard this turn" or "one or more cards left your graveyard this turn":
                return (rules, _, source) => rules.HasZoneFact(source.Controller, LeftGraveyardBit);
            case "a permanent you controlled left the battlefield this turn":
                return (rules, _, source) => rules.HasZoneFact(source.Controller, LeftBattlefieldBit);
            // Void (Edge of Eternities): any player's nonland permanent left, or a warped cast.
            case "a nonland permanent left the battlefield this turn":
                return (rules, _, _) => rules._nonlandLeftBattlefieldThisTurn;
            case "a spell was warped this turn":
                return (rules, _, _) => rules._warpedCastThisTurn;
            case "a modified creature died under your control this turn":
                return (rules, _, source) => rules.HasZoneFact(source.Controller, ModifiedCreatureDiedBit);
            case "you descended this turn" or "you've descended this turn":
                return (rules, _, source) => rules.HasZoneFact(source.Controller, DescendedBit);
            case "you didn't cast it from your hand" or "you didn't cast ~ from your hand":
                return (rules, _, source) => rules.CastFromThisTurn(source.Id) != ZoneKind.Hand;
            case "a player lost life this turn":
                return (rules, state, _) => state.Players.Any(player => rules.LifeLostThisTurn(player.Id) > 0);
            // The cast facts of the permanent (SpentManaEntry): CR 603.4 checks them as the ability triggers and resolves.
            case "you cast it from your hand" or "you cast ~ from your hand" or "you cast him from your hand" or "you cast her from your hand":
                return (rules, _, source) => rules.CastFromThisTurn(source.Id) == ZoneKind.Hand;
            case "you cast it" or "it was cast" or "you cast ~" or "you cast him" or "you cast her" or "~ was cast":
                return (rules, _, source) => rules.CastFromThisTurn(source.Id) is not null;
        }
        if (SpentManaEntry.ReadCastCondition(condition, arrival: true) is { } spentCast)
            return (_, _, source) => spentCast(source);
        if (SpentColor().Match(condition) is { Success: true } spent)
        {
            var letter = spent.Groups["c"].Value;
            return (rules, _, source) => rules.CastColorsThisTurn(source.Id).Contains(letter, StringComparison.Ordinal);
        }
        if (SpentTreasure().IsMatch(condition))
            return (_, _, source) => SpentManaEntry.RecordedArrivalRestrictions(source).Contains("treasure", StringComparer.Ordinal);
        if (CastAtLeast().Match(condition) is { Success: true } cast
            && SpellInterpreter.Number(cast.Groups["n"].Value) is { } castFloor && castFloor is > 0 and < 1000)
            return cast.Groups["who"].Value switch
            {
                "a player" => (rules, state, _) => state.Players.Any(player => SpellCastCounts.OfPlayer(state, player.Id, false, state.TurnNumber) >= castFloor),
                "an opponent" => (rules, state, source) => state.Players.Any(player => player.Id != source.Controller && SpellCastCounts.OfPlayer(state, player.Id, false, state.TurnNumber) >= castFloor),
                _ => (rules, state, source) => SpellCastCounts.OfPlayer(state, source.Controller, false, state.TurnNumber) >= castFloor,
            };
        if (LostAtLeast().Match(condition) is { Success: true } lost
            && int.TryParse(lost.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var floor) && floor is > 0 and < 1000)
            return lost.Groups["who"].Value switch
            {
                "a player" => (rules, state, _) => state.Players.Any(player => rules.LifeLostThisTurn(player.Id) >= floor),
                "an opponent" => (rules, state, source) => state.Players.Any(player => player.Id != source.Controller && rules.LifeLostThisTurn(player.Id) >= floor),
                _ => (rules, _, source) => rules.LifeLostThisTurn(source.Controller) >= floor,
            };
        return GainedAtLeast().Match(condition) is { Success: true } match
            && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 1000
            ? (rules, _, source) => rules._lifeGainedThisTurn.GetValueOrDefault(source.Controller) >= n
            : null;
    }

    private void RecordCreatureDeath(MatchState state, CardInstanceId cardId)
    {
        _creatureDeathsThisTurn++;
        // The same fact as a snapshot-safe resource, read by Tragic Slip's morbid amount, the
        // death-count triggers and the subtype/nontoken counts ("for each Zubera that died this turn").
        var card = state.Cards.TryGet(cardId);
        var isToken = card?.IsToken ?? false;
        var subtypes = card is { IsFaceDown: false }
            ? CurrentSubtypeSymbols(state, cardId).ToArray() : Array.Empty<string>();
        foreach (var player in state.Players)
        {
            player.Resources.Set(TragicSlipEffect.CreatureDiedTurnKey, state.TurnNumber);
            player.Resources.Add(InterveningIfGate.CreatureDeathCountKey, 1);
            if (!isToken) player.Resources.Add(InterveningIfGate.NontokenCreatureDeathCountKey, 1);
            foreach (var subtype in subtypes)
                player.Resources.Add(InterveningIfGate.DeathSubtypePrefix + subtype, 1);
        }
    }

    internal static string DeathSubtypeKey(string subtype) =>
        InterveningIfGate.DeathSubtypePrefix + (CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(subtype), out var canonical)
            ? canonical : subtype);

    // Zone-change facts of this turn per player (CR 700.11 descend, "a card left your graveyard this turn", "a permanent you
    // controlled left the battlefield this turn"): one bit per kind in a mask per player.
    private const string ZoneFactsPrefix = "magic.turn-zone-facts:";
    private const int LeftGraveyardBit = 1, LeftBattlefieldBit = 2, DescendedBit = 4, ModifiedCreatureDiedBit = 8;
    private readonly Dictionary<PlayerId, int> _zoneFactsThisTurn = new();
    private const string NonlandLeftKey = "magic.turn-nonland-left:", WarpedCastKey = "magic.turn-warped:";
    private bool _nonlandLeftBattlefieldThisTurn, _warpedCastThisTurn;

    private void RecordZoneFacts(MatchState state, CardInstanceId id, ZoneId from, ZoneId to)
    {
        if (from == to || state.Cards.TryGet(id) is not { } card) return;
        void Mark(PlayerId player, int bit) => _zoneFactsThisTurn[player] = _zoneFactsThisTurn.GetValueOrDefault(player) | bit;
        if (from.Kind == ZoneKind.Graveyard && to.Kind != ZoneKind.Graveyard) Mark(card.Owner, LeftGraveyardBit);
        if (from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield)
        {
            Mark(card.Controller, LeftBattlefieldBit);
            // Void's fact is global: any player's nonland permanent that left this turn.
            if (!state.Cards.GetDefinition(id).Types.Any(type => type.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Contains(MagicCardTypes.Land, StringComparer.Ordinal)))
                _nonlandLeftBattlefieldThisTurn = true;
        }
        // A permanent card (not a token) put into its owner's graveyard from anywhere.
        if (to.Kind == ZoneKind.Graveyard && from.Kind != ZoneKind.Graveyard && !card.IsToken
            && MagicCardTypes.IsPermanent(state.Cards.GetDefinition(id).Types)) Mark(card.Owner, DescendedBit);
        // Tomb Hex's landfall rider: a snapshot-safe fact like Tragic Slip's death turn.
        if (to.Kind == ZoneKind.Battlefield && from.Kind != ZoneKind.Battlefield
            && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land))
            state.Player(card.Controller).Resources.Set(TombHexEffect.LandEnteredTurnKey, state.TurnNumber);
    }

    private bool HasZoneFact(PlayerId player, int bit) => (_zoneFactsThisTurn.GetValueOrDefault(player) & bit) != 0;

    internal long CreatureDeathsThisTurn => _creatureDeathsThisTurn;

    // The cast facts of permanents that entered as resolving spells this turn (CR 601.2i, 603.4): the zone each was cast
    // from and the colors of mana spent to cast it, for "if you cast it from your hand" and "if {R} was spent to cast it".
    private const string CastFactsPrefix = "magic.turn-cast-facts:";
    private readonly Dictionary<CardInstanceId, (ZoneKind From, string Colors, bool Entered)> _castFactsThisTurn = new();

    private void RecordCastFrom(CardInstanceId card, ZoneId origin) => _castFactsThisTurn[card] = (origin.Kind, string.Empty, false);

    /// <summary>A permanent arrives: the resolving spell keeps its cast facts; any other arrival is a new object (CR 400.7).</summary>
    internal const string WasCastTag = "magic.was-cast";

    private void NoteCastEntry(MatchState state, CardInstanceId card, ZoneId from)
    {
        if (state.Cards.TryGet(card) is { } cast)
        {
            // Only a card whose text asks for a lasting "was cast" carries the tag (snapshots compare tags).
            cast.Tags.Remove(WasCastTag);
            if (from.Kind == ZoneKind.Stack && state.Cards.GetDefinition(card) is { } printed
                && printed.OracleText.Contains("as long as it was cast", StringComparison.OrdinalIgnoreCase))
                cast.Tags.Add(WasCastTag);
        }
        if (from.Kind == ZoneKind.Stack && _castFactsThisTurn.TryGetValue(card, out var facts) && !facts.Entered
            && state.Cards.TryGet(card) is { } arriving)
            _castFactsThisTurn[card] = (facts.From, SpentManaEntry.RecordedColors(arriving), true);
        else _castFactsThisTurn.Remove(card);
    }

    internal ZoneKind? CastFromThisTurn(CardInstanceId card) =>
        _castFactsThisTurn.TryGetValue(card, out var facts) && facts.Entered ? facts.From : null;

    internal string CastColorsThisTurn(CardInstanceId card) =>
        _castFactsThisTurn.TryGetValue(card, out var facts) && facts.Entered ? facts.Colors : string.Empty;

    private void RecordLifeGained(PlayerId player, int amount)
    {
        if (amount > 0) _lifeGainedThisTurn[player] = _lifeGainedThisTurn.GetValueOrDefault(player) + amount;
    }

    private void ClearTurnFacts(MatchState? state = null)
    {
        _creatureDeathsThisTurn = 0;
        _lifeGainedThisTurn.Clear();
        _lifeLostThisTurn.Clear();
        _castFactsThisTurn.Clear();
        _zoneFactsThisTurn.Clear();
        _nonlandLeftBattlefieldThisTurn = false;
        _warpedCastThisTurn = false;
        // The resource mirror of life lost this turn (state-only conditions read it); a snapshot
        // restore passes no state and keeps the amounts serialized on the players.
        if (state is not null)
            foreach (var player in state.Players)
            {
                player.Resources.Set(InterveningIfGate.LifeLostTurnKey, 0);
                player.Resources.Set(InterveningIfGate.LifeGainEventsKey, 0);
                player.Resources.Set(InterveningIfGate.LifeLostEventsKey, 0);
                player.Resources.Set(InterveningIfGate.LastTurnCreatureEntriesKey, player.Resources[InterveningIfGate.CreatureEntriesTurnKey]);
                player.Resources.Set(InterveningIfGate.CreatureEntriesTurnKey, 0);
                player.Resources.Set(InterveningIfGate.MountVehicleEntriesTurnKey, 0);
                player.Resources.Set(InterveningIfGate.CreatureDeathCountKey, 0);
                player.Resources.Set(InterveningIfGate.NontokenCreatureDeathCountKey, 0);
                foreach (var key in player.Resources.Amounts.Keys.Where(key =>
                             key.StartsWith(InterveningIfGate.DeathSubtypePrefix, StringComparison.OrdinalIgnoreCase)).ToArray())
                    player.Resources.Set(key, 0);
                player.Resources.Set(InterveningIfGate.CardsDrawnTurnKey, 0);
                player.Resources.Set(SimulacrumEffect.DamageDealtTurnKey, 0);
            }
    }

    private void CaptureTurnFacts(IDictionary<string, long> counters)
    {
        if (_creatureDeathsThisTurn > 0) counters.Add(CreatureDeathsKey, _creatureDeathsThisTurn);
        foreach (var (player, amount) in _lifeGainedThisTurn)
            counters.Add(FormattableString.Invariant($"{LifeGainedPrefix}{player.Value}"), amount);
        foreach (var (player, amount) in _lifeLostThisTurn)
            counters.Add(FormattableString.Invariant($"{LifeLostPrefix}{player.Value}"), amount);
        foreach (var (player, mask) in _zoneFactsThisTurn)
            if (mask != 0) counters.Add(FormattableString.Invariant($"{ZoneFactsPrefix}{player.Value}"), mask);
        if (_nonlandLeftBattlefieldThisTurn) counters.Add(NonlandLeftKey, 1);
        if (_warpedCastThisTurn) counters.Add(WarpedCastKey, 1);
        // One number per card: the cast zone, whether it has entered, and the spent colors as a WUBRG bit mask.
        foreach (var (card, facts) in _castFactsThisTurn)
            counters.Add(FormattableString.Invariant($"{CastFactsPrefix}{card.Value}"),
                ((long)facts.From << 8) | (facts.Entered ? 1L << 5 : 0) | facts.Colors.Aggregate(0L, (mask, letter) => mask | (1L << "WUBRG".IndexOf(letter))));
    }

    private void RestoreTurnFacts(IReadOnlyDictionary<string, long> counters)
    {
        ClearTurnFacts();
        foreach (var (key, value) in counters)
            if (key == CreatureDeathsKey && value > 0) _creatureDeathsThisTurn = value;
            else if (key.StartsWith(CastFactsPrefix, StringComparison.Ordinal) && value >= 0
                     && long.TryParse(key.AsSpan(CastFactsPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var castCard)
                     && Enum.IsDefined(typeof(ZoneKind), (int)(value >> 8)))
                _castFactsThisTurn[new CardInstanceId(castCard)] = ((ZoneKind)(int)(value >> 8),
                    string.Concat("WUBRG".Where((_, index) => (value & (1L << index)) != 0)), (value & (1L << 5)) != 0);
            else if (key == NonlandLeftKey) _nonlandLeftBattlefieldThisTurn = value > 0;
            else if (key == WarpedCastKey) _warpedCastThisTurn = value > 0;
            else if (key.StartsWith(ZoneFactsPrefix, StringComparison.Ordinal) && value is > 0 and < 8
                     && int.TryParse(key.AsSpan(ZoneFactsPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var seat))
                _zoneFactsThisTurn[new PlayerId(seat)] = (int)value;
            else if (key.StartsWith(LifeLostPrefix, StringComparison.Ordinal) && value > 0
                     && int.TryParse(key.AsSpan(LifeLostPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var loser))
                _lifeLostThisTurn[new PlayerId(loser)] = value;
            else if (key.StartsWith(LifeGainedPrefix, StringComparison.Ordinal) && value > 0
                     && int.TryParse(key.AsSpan(LifeGainedPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                _lifeGainedThisTurn[new PlayerId(id)] = value;
    }
}

/// <summary>"the player with the most life gains control of ~" (Ghazban Ogre, Wild Dogs): a
/// permanent control change to the unique most-life player, judged at resolution.</summary>
internal sealed class GainControlByMostLifeEffect : EffectComponent
{
    public override string Id => "gain-control-by-most-life";
    public override string Describe() => "the player with the most life gains control of this creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source
            || InterveningIfGate.UniqueMostLifePlayer(context.State) is not { } player
            || player == source.Controller) return;
        source.Controller = player;
        source.HasSummoningSickness = true;
        context.Log($"{player} gains control of {MagicCardNames.Name(context, source)}.");
    }
}
