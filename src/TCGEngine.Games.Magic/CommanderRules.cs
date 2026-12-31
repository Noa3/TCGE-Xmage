// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Commander-specific helpers; normal Magic player-loss rules still apply (CR 903.1).</summary>
public sealed class CommanderRules
{
    /// <summary>CR 903.7: each Commander player starts with 40 life.</summary>
    public const int CommanderStartingLife = 40;

    /// <summary>CR 704.5a: a player with zero or less life loses the game.</summary>
    public const int CommanderLifeFloor = 0;

    // Keep the existing constructor contract; player loss never redirects damage to opponents.
    public CommanderRules(Func<MatchState, PlayerId, IReadOnlyList<PlayerId>> opponentsOf)
    {
        ArgumentNullException.ThrowIfNull(opponentsOf);
    }

    /// <summary>Applies CR 704.5a without changing life totals or dealing additional damage.</summary>
    public bool ApplyLifeFloor(MatchState state, IEffectRuntime runtime, PlayerId player)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(runtime);
        var p = state.Player(player);
        if (p.HasLost || p.Life > CommanderLifeFloor || MagicLossProtection.PreventsGameLoss(state, player))
            return false;

        runtime.PlayerLost(player, "Life total reached 0 or less");
        return true;
    }

    /// <summary>Checks each seat for the normal Magic life-loss condition.</summary>
    public bool ApplyToAll(MatchState state, IEffectRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(runtime);
        var eliminated = false;
        foreach (var player in state.Players)
            eliminated |= ApplyLifeFloor(state, runtime, player.Id);
        return eliminated;
    }

    /// <summary>Records a failed draw for the normal Magic SBA loss check (CR 704.5b).</summary>
    public void OnPlayerCannotDraw(MatchState state, IEffectRuntime runtime, PlayerId player)
    {
        ArgumentNullException.ThrowIfNull(state);
        state.Player(player).LostByDeckOut = true;
    }

    /// <summary>
    /// Combat damage a player has taken from a single commander, per attacker (CR 903.10a / 104.3j).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Die Regel sind 21 Kampfschaden von DEMSELBEN Kommandeur ueber das ganze Spiel</b> - nicht
    /// 40 Schaden von irgendwoher, was dieser Code implementierte und was seine Kommentare behaupteten.
    /// Zwei Fehler, und der zweite ist der gefaehrlichere.
    /// </para>
    /// <para>
    /// <b>Falsche Zahl.</b> Die 40 sind das Startleben eines Commander-Spiels (CR 903.7 bzw.
    /// 103.4c), abgelesen als Schadensgrenze. Das ist um 19 Punkte zu mild.
    /// </para>
    /// <para>
    /// <b>Falsche Menge - und das ist der Fehler, der die Regel falsch statt zu milde macht.</b> Die
    /// Regel zaehlt die Schaden EINES Kommandeurs, nicht die des Tisches. Ein 40/4-Kommandeur, der
    /// 25 abbekommen hat, verliert; wer 25 aus vier verschiedenen Quellen kriegt - oder aus
    /// derselben zweimal, einmal als Kampfschaden und einmal aus einem Drain-Effekt - nicht. Der
    /// Schluessel ist deshalb (Opfer, Kommandeur), damit hier nicht versehentlich eine Gesamtsumme
    /// abgefragt werden kann.
    /// </para>
    /// <para>
    /// <b>Nur Kampfschaden.</b> Drain- und Opferschaden zaehlen nie mit, weil die Regel
    /// Kampfschaden sagt. Wer drains, stirbt nach 104.3b; wer von seinem Kommandeur 21 abbekommt,
    /// stirbt nach dieser Regel - in beliebiger Reihenfolge.
    /// </para>
    /// <para>
    /// Die alte Nummer 907.10a ist Commander vor der Umnummerierung von "Casual Variants". Jetzt
    /// ist es 903.10a, und 104.3j nennt denselben Verlust als zustandsbasierte Aktion. Beide stehen
    /// hier, damit ein spaeterer Leser nicht raten muss, aus welcher Aera dieser Code stammt.
    /// </para>
    /// </remarks>
    private readonly Dictionary<(PlayerId Opfer, CardInstanceId Commander), int> _kommandeurSchaden = new();

    private readonly HashSet<CardInstanceId> _designatedCommanders = new();

    /// <summary>Tag stamped on the designated commander's card instance at setup, so
    /// state-only static readers ("Commander creatures you control ...") can find it
    /// without the rules instance. Snapshotted with the card.</summary>
    internal const string CommanderTag = "magic.commander";

    internal bool IsDesignatedCommander(CardInstanceId source) => _designatedCommanders.Contains(source);
    internal IEnumerable<CardInstanceId> DesignatedCommanders => _designatedCommanders;
    internal void DesignateCommander(CardInstanceId source) => _designatedCommanders.Add(source);
    internal void RestoreDesignations(IEnumerable<CardInstanceId> sources)
    {
        _designatedCommanders.Clear();
        _designatedCommanders.UnionWith(sources);
    }

    /// <summary>Records damage a player has taken, for the Commander damage rule.</summary>
    /// <param name="state">The match whose damage is being recorded.</param>
    /// <param name="player">Who took the damage.</param>
    /// <param name="amount">How much. Non-positive amounts are ignored.</param>
    /// <param name="quelle">
    /// The permanent that dealt it, and whether it was combat damage. Both are load-bearing: without
    /// the source the rule cannot tell one commander's 21 from the table's 21, and without the flag
    /// it counts a drain effect, which CR 903.10a does not.
    /// </param>
    public void RecordDamageTaken(
        MatchState state,
        PlayerId player,
        int amount,
        CardInstanceId? quelle = null,
        bool kampfschaden = false)
    {
        if (amount <= 0)
            return;

        if (kampfschaden && quelle is { } q && q.IsValid)
        {
            var schluessel = (player, q);
            _kommandeurSchaden.TryGetValue(schluessel, out var bisher);
            _kommandeurSchaden[schluessel] = (int)Math.Min(int.MaxValue, (long)bisher + amount);
        }

        // Only record here. Loss is an SBA and must respect protection, including after it expires.
        // Commander damage never rewrites the player's life total.
    }

    /// <summary>
    /// How much combat damage this player has taken from one commander (CR 903.10a).
    /// </summary>
    /// <param name="player">Who took the damage.</param>
    /// <param name="kommandeur">Which commander dealt it.</param>
    public int CommanderDamageTaken(PlayerId player, CardInstanceId kommandeur) =>
        _kommandeurSchaden.TryGetValue((player, kommandeur), out var v) ? v : 0;

    /// <summary>
    /// Whether this player has been eliminated by the Commander damage rule.
    /// </summary>
    /// <remarks>
    /// <b>True when ANY single commander has reached 21.</b> Not when the table total has, and not
    /// when the life total is under 20 - that one is CR 104.3b and a different rule entirely, checked
    /// elsewhere. Keeping them apart is the point: a Commander game ends in three different ways and
    /// a table where all three are checked against the same number is a table where one of them is
    /// wrong.
    /// </remarks>
    public bool ExceedsCommanderLimit(PlayerId player) =>
        _kommandeurSchaden.Any(d => d.Key.Opfer == player && d.Value >= CommanderDamageLimit);

    /// <summary>All damage figures, for the match log and for a rules-correct total.</summary>
    public IEnumerable<(PlayerId Opfer, CardInstanceId Commander, int Schaden)> CommanderDamage =>
        _kommandeurSchaden.Select(d => (d.Key.Opfer, d.Key.Commander, d.Value));

    /// <summary>CR 903.10a / 104.3j: 21 or more combat damage from the same commander.</summary>
    /// <remarks>
    /// <b>21, not 40.</b> The 40 is the starting life total of a Commander game (CR 903.7), and it is
    /// the number this constant used to hold. The two are unrelated quantities, and a rule limit read
    /// off a life total is a rule that nobody would have written on purpose.
    /// </remarks>
    public const int CommanderDamageLimit = 21;

    /// <summary>Replaces the tracker with already validated snapshot entries.</summary>
    internal void RestoreDamageTracking(IEnumerable<(PlayerId Victim, CardInstanceId Source, int Amount)> damage)
    {
        _kommandeurSchaden.Clear();
        foreach (var (victim, source, amount) in damage)
            _kommandeurSchaden[(victim, source)] = amount;
    }

    /// <summary>Clears the damage tracking. Called when a match starts.</summary>
    public void ResetDamageTracking() => _kommandeurSchaden.Clear();

    /// <summary>True when this match is being played with Commander rules.</summary>
    public static bool IsCommanderGame(int seats, Seating seating) =>
        seating == Seating.FreeForAll && seats >= 3;
}