// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The cards a game with the attack multiple players option (CR 802) refuses before it starts, because this engine does
/// not run them exactly when every opponent is a defending player (exact or absent). This list is the authority for what
/// is still refused there.
/// </summary>
/// <remarks>
/// <para>
/// The text is read as <see cref="MagicTeamCardGate"/> reads it: rules text with reminder text removed and the card's own
/// name replaced, so a keyword whose per-attacker reading is exact (annihilator, afflict, dethrone) passes on its keyword.
/// </para>
/// <para>
/// <b>What is refused: "defending player" outside the shapes below.</b> CR 802.2a makes it the player an attacking creature
/// attacks when the ability is that creature's or is about it, and otherwise a choice of the ability's controller among
/// every defending player - every opponent (CR 802.2). The engine reads the first case per creature: effects
/// (<see cref="DefendingPlayer.Of(EffectContext)"/>), and every "... defending player controls" subject while such an
/// ability is resolved or has its targets chosen (<see cref="DefendingPlayer.For"/>). Any other "defending player" - a
/// spell's, an activated ability's, a static ability's, blocker piles - would need the per-creature or chosen reading where
/// the engine has none, and is refused.
/// </para>
/// <para>
/// <b>The "defending player" shapes that pass, each read per attacking creature:</b>
/// - an attack (or "becomes blocked") trigger of the creature itself, of the creature an Equipment or Aura is attached to
///   ("whenever equipped creature attacks"), or one an Aura grants in quotes, whose every "defending player" is a
///   per-attacker instruction (loses / mills / discards / gets / is dealt N damage) or the controller of a target, "each"
///   or "all" subject ("tap target creature defending player controls", "deals 1 damage to each creature defending player
///   controls");
/// - "~ can't attack unless defending player controls a [basic land type]": a restriction about the player each creature
///   attacks, judged per attacked player (CR 802.3a, <c>MagicRules.ValidateMultiplayerAttack</c>);
/// - Gaea's Liege's attacking characteristic (<c>MagicRules.AttackDefender</c>);
/// - "~ can't be blocked unless all creatures defending player controls block it" (Tromokratis): judged against the
///   creatures of the player it attacks;
/// - an activated ability of the creature itself that can be activated only while it is attacking, whose "defending player"
///   is the controller of its target (Ancient Hellkite: the activation is offered, validated and resolved in
///   <see cref="DefendingPlayer.For"/>'s scope, <c>MagicRules.PerAttackerDefendingPlayer.cs</c>);
/// - "each attacking creature gets +N/+0 until end of turn for each ... defending player controls" (Mercadia's Downfall):
///   counted for each attacking creature against the player it attacks (<see cref="PerAttackerCount"/>).
/// </para>
/// <para>
/// <b>No longer here.</b> Ninjutsu, commander ninjutsu and sneak: the creature enters attacking the player or planeswalker
/// the returned creature was attacking (CR 702.49c, 702.190b), carried from the cost to the creature
/// (<see cref="MagicRules.PutOntoBattlefieldAttacking"/>). Mobilize: its controller chooses what each token attacks
/// (CR 508.4, <see cref="EntryAttackChoice"/>). Myriad: a token copy for each other opponent who is chosen, attacking that
/// player or a planeswalker they control, exiled at end of combat (CR 702.116a, <see cref="MyriadEffect"/>). Encore: each
/// token must attack its own opponent if able (CR 702.141a, 802.3a, <see cref="EncoreAttacks"/>).
/// </para>
/// </remarks>
internal static partial class MagicMultiplayerAttackCardGate
{
    // An attack trigger of the creature itself or of the creature an Equipment or Aura is attached to, after an optional
    // ability word ("delirium — "): "defending player" is the player that creature attacks (CR 802.2a).
    // "Whenever a creature you control attacks" (Hellrider, Campaign of Vengeance), "... with power 2 or less" (Raid Bombardment),
    // "Whenever a Sliver you control attacks" (Leeching Sliver): CreatureAttackTriggers collects one trigger per attacking creature with
    // it as the event object; "Whenever a Dragon you control attacks" (Silumgar, the Drifting Death) the same.
    // "Whenever a creature you control with a +1/+1 counter on it attacks" (Elite Scaleguard): the trigger's event object is that
    // attacking creature (DefendingPlayer.For/Of read it), so "defending player" is the player it attacks; measured at four seats in
    // MultiplayerGateAttackerTriggerTests.
    [GeneratedRegex(@"\A(?:[a-z]+ \u2014 )?whenever (?:~|this creature|equipped creature|enchanted creature|a creature you control with a \+1/\+1 counter on it|(?:a|an) (?:creature|sliver|dragon) you control(?: with power \d+ or less)?) (?:attacks|attacks and isn't blocked|becomes blocked), ",
        RegexOptions.CultureInvariant)]
    private static partial Regex AttackTrigger();

    // An Aura that grants the enchanted creature an attack trigger: enchanted creature [gets +N/+N and] has "whenever this
    // creature attacks, ...".
    [GeneratedRegex(@"\Aenchanted creature (?:gets [+-]\d+/[+-]\d+ and )?has ""(?<granted>whenever this creature attacks, [^""]+)""\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex GrantedAttackTrigger();

    // The instructions DefendingPlayer.Read turns into DefendingPlayerEffect, the ones read per attacking creature.
    // "it deals damage equal to its power to defending player" (Mage Slayer, AttachedHostPowerToDefendingPlayerDamageEffect).
    [GeneratedRegex(@"defending player (?:loses|mills|discards|gets|may draw|puts the top) |deals \d+ damage to defending player|deals damage equal to its power to defending player", RegexOptions.CultureInvariant)]
    private static partial Regex PerAttackerInstruction();

    // "defending player" as the controller of a target, "each" or "all" subject (PermanentSubject, read per attacking creature
    // through DefendingPlayer.For).
    // "creatures defending player controls get -1/-1" (Silumgar) and "target card from defending player's graveyard" (Graven
    // Abomination) are the same per-attacker subjects (MultiplayerGateDefendingPlayerTriggerTests).
    [GeneratedRegex(@"\b(?:target|each|all) [a-z ,]+? defending player controls\b|\bcreatures defending player controls get |\btarget card from defending player's graveyard\b", RegexOptions.CultureInvariant)]
    private static partial Regex DefendingPlayerSubject();

    // "~ can't attack unless defending player controls an Island." (CR 802.3a: judged against the player each creature attacks).
    [GeneratedRegex(@"\A~ can't attack unless defending player controls (?:a|an) (?:plains|island|swamp|mountain|forest)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttackLandRestriction();

    // An activated ability of the creature itself, activated only while it is attacking, whose "defending player" controls its
    // target (Ancient Hellkite): read per attacking creature where the activation is offered, validated and resolved (CR 802.2a).
    [GeneratedRegex(@"\A(?:\{[a-z0-9/]+\})+: ~ deals \d+ damage to target creature defending player controls\. activate (?:this ability )?only if ~ is attacking\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex AttackingCreatureActivation();

    // "Each attacking creature gets +N/+0 until end of turn for each ... defending player controls." (Mercadia's Downfall): the
    // count is taken for each attacking creature against the player it attacks (CR 802.2a, PerAttackerCount).
    [GeneratedRegex(@"\Aeach attacking creature gets \+\d+/\+0 until end of turn for each [a-z ]+? defending player controls\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex PerAttackerCountedPump();

    // "~ can't be blocked unless all creatures defending player controls block it." (Tromokratis): the number of blockers is
    // counted among the creatures of the player it attacks, where blocks are offered and validated (CR 802.2a, 802.4a).
    [GeneratedRegex(@"\A(?:~|this creature) can't be blocked unless all creatures defending player controls block it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AllBlockersRestriction();

    // Gaea's Liege (GaeasLiegeRecipe): "defending player" in its own attacking characteristic is the player it attacks,
    // which MagicRules.AttackDefender reads per attacking creature (CR 802.2a).
    private const string GaeasLiegeAttacking =
        "as long as ~ is attacking, its power and toughness are each equal to the number of forests defending player controls";

    /// <summary>The rules text phrase that keeps this card out of a game whose attacks may go to several players, or null.</summary>
    // Kazuul, Tyrant of the Cliffs (KazuulTriggers): one trigger per attacking creature, met only when that creature attacks this
    // permanent's controller (KazuulAttackCondition, CombatContext.DefenderOf), so "you're the defending player" is per creature.
    [GeneratedRegex(@"\Awhenever a creature an opponent controls (?:attacks|ataccks), if you're the defending player, (?:put|create) a 3/3 red (?:ogre|oger) creature token (?:onto the battlefield )?unless that creature's controller pays \{3\}\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex KazuulLine();

    // "~ can't attack unless/if defending player ..." (Orgg, Goblin Goon, Mogg Jailer, Mogg Toady, Goblin Mutant, Monstrous Hound,
    // Chained Throatseeker, Vantress Gargoyle, Whimwader, Lurking Green Dragon): an attack on several players is validated group by
    // group against the player that group attacks (MagicRules.AttackMultiplePlayers, CR 508.1c, 802.3a);
    // MultiplayerGateAttackRestrictionTests.
    [GeneratedRegex(@"\A~ can't attack (?:unless defending player (?:controls an? (?:blue permanent|creature with flying)|is poisoned|has seven or more cards in their graveyard)|unless you control more (?:creatures|lands) than defending player|if defending player controls an untapped creature with power \d+ or (?:greater|less))\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex PerDefenderAttackRestriction();

    internal static string? RefusedPhrase(CardDefinition definition)
    {
        var text = MagicTeamCardGate.RulesText(definition);
        if (text.Length == 0)
            return null;
        // A legendary card's short name ("The Wasp" of "The Wasp, Winsome Avenger") is its own name too.
        var comma = definition.Name.IndexOf(", ", StringComparison.Ordinal);
        if (comma > 0)
            text = text.Replace(definition.Name[..comma].ToLowerInvariant(), "~", StringComparison.Ordinal);
        foreach (var line in text.Split(['$', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!line.Contains("defending player", StringComparison.Ordinal)
                || !line.Replace(GaeasLiegeAttacking, string.Empty, StringComparison.Ordinal).Contains("defending player", StringComparison.Ordinal)
                || AttackLandRestriction().IsMatch(line) || AttackingCreatureActivation().IsMatch(line) || PerAttackerCountedPump().IsMatch(line)
                || AllBlockersRestriction().IsMatch(line) || KazuulLine().IsMatch(line) || PerDefenderAttackRestriction().IsMatch(line))
                continue;
            var trigger = GrantedAttackTrigger().Match(line) is { Success: true } granted ? granted.Groups["granted"].Value : line;
            if (!AttackTrigger().IsMatch(trigger)
                || CountOf(trigger, "defending player") != PerAttackerInstruction().Count(trigger) + DefendingPlayerSubject().Count(trigger))
                return "defending player";
        }
        return null;
    }

    private static int CountOf(string text, string phrase)
    {
        var count = 0;
        for (var index = text.IndexOf(phrase, StringComparison.Ordinal); index >= 0; index = text.IndexOf(phrase, index + phrase.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}

/// <summary>What a table with several opponents asks of a deck, for a client that offers decks before a room exists.</summary>
public static class MagicTableCards
{
    /// <summary>
    /// Whether this card is refused at a table where attacks may go to several players (CR 802): the same answer
    /// <see cref="MagicRules.PreflightMatch"/> gives when such a match is started.
    /// </summary>
    public static bool NeedsASingleOpponent(CardDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return MagicMultiplayerAttackCardGate.RefusedPhrase(definition) is not null;
    }
}

public sealed partial class MagicRules
{
    /// <summary>
    /// Admission hook of <see cref="PreflightMatch"/> and <see cref="AdmitMatch"/>: a game of more than two players
    /// without shared team turns plays the attack multiple players option (CR 802, 806.2b, 808.3a), and a deck holding a
    /// card this engine cannot run exactly there is refused before a seed is drawn (<see cref="MagicMultiplayerAttackCardGate"/>).
    /// </summary>
    private MatchAdmission? RefuseMultiplayerAttackMatch(MatchConfig config, IReadOnlyList<SeatDeck> seats)
    {
        if (seats.Count <= 2 || TeamTurns is not null)
            return null;
        var format = MagicFormat.ByName(config.Options.GetValueOrDefault("format"));
        if (IsTwoHeadedGiant(format) || ArchenemyTeamTurns(format, config.Options, seats.Select(seat => seat.Seat).ToArray()) is not null)
            return null;

        var diagnostics = new List<MatchAdmissionDiagnostic>();
        foreach (var seat in seats)
        foreach (var id in seat.Cards.Distinct(StringComparer.Ordinal))
            if (_pool.Find(id) is { } definition && MagicMultiplayerAttackCardGate.RefusedPhrase(definition) is { } phrase)
                diagnostics.Add(MatchAdmissionDiagnostic.ForDeck(seat.Seat, seat.DeckId,
                    $"{seat.Seat} ({seat.DisplayName}) deck '{seat.DeckId}': {definition.Name} says \"{phrase}\", which attacks on several players do not run exactly yet."));

        return diagnostics.Count == 0 ? null : MatchAdmission.Refuse(
            "The match was refused before it started: a deck contains a card whose rules for attacking several players are not supported yet.",
            diagnostics.ToArray());
    }
}
