// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Goad" (CR 701.15) - a keyword action that makes a creature goaded until the next turn of the
/// controller of the spell or ability that caused it to be goaded.
/// </summary>
/// <remarks>
/// <para>
/// <b>A goaded creature attacks each combat if able and attacks a player other than the controller
/// of the object or ability that caused it to be goaded if able.</b> That is a requirement checked
/// when attackers are declared - "if able" is the whole of it, so a goaded creature that cannot
/// attack is not a forced attacker. Goad does not restrict blocking; a separate printed ability
/// such as Bothersome Quasit's is its own static rule.
/// </para>
/// <para>
/// <b>It expires on the goading controller's next turn, which is not the same turn.</b> "Until your
/// next turn" is a turn number, and the number is stored on the status. Modelling it as a boolean that
/// somebody clears at the start of a turn gets it wrong in both directions: cleared too early, the
/// creature stops being forced to attack in a window where it still is; cleared too late, it is
/// forced to attack in a window where the card has stopped saying so. The status therefore carries
/// the turn it lasts until and nothing else decides when it ends.
/// </para>
/// <para>
/// <b>Multiple players can goad the same creature; the same player goading it again has no effect.</b>
/// CR 701.15c-d: each distinct goader adds an attack requirement, while repeating one player's goad
/// does not create another or push the end out. The goaders are recorded on the status entries.
/// </para>
/// <para>
/// <b>A goad is a status, not a keyword, and not a stat.</b> It is stored on the card instance and it
/// survives a snapshot, because a rolled-back match must restore whether a creature was goaded - a
/// goad that vanished in a rollback would let a player escape a card by pressing undo.
/// </para>
/// </remarks>
public static class Goad
{
    /// <summary>The kind under which a goad is stored in <see cref="CardInstance.TurnBound"/>.</summary>
    public const string Kind = "goad";

    /// <summary>Whether the creature carries a goad right now.</summary>
    public static bool IsGoaded(CardInstance creature) => creature.HasTurnBound(Kind);

    /// <summary>
    /// Whether the engine enforces the attack requirement of a goad (CR 701.15b).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>True.</b> A goaded creature must be declared as an attacker whenever it can attack a
    /// defending player at no cost, and it must attack a player other than a player who goaded it
    /// whenever it can do so at no cost. Goadedness is tracked per goading player on the status
    /// entry, so multiple goaders create multiple requirements and the same player goading a
    /// creature again has no effect (CR 701.15c-d).
    /// </para>
    /// <para>
    /// The checks live in <c>MagicRules.ValidateAttack</c>, <c>ValidateMultiplayerAttack</c> and
    /// <c>ValidateTeamAttack</c> beside the other "attacks each combat if able" requirements
    /// (CR 508.1d).
    /// </para>
    /// </remarks>
    public const bool AngriffszwangDurchgesetzt = true;
    /// <summary>Whether the engine enforces the attack requirement of a goad (CR 701.15b).</summary>
    public static bool MustAttackIfAbleEnforced => AngriffszwangDurchgesetzt;

    /// <summary>
    /// The single player a goaded creature is required to attack, or null when no single seat is forced.
    /// </summary>
    /// <remarks>
    /// In a duel the only opposing player is the required target. In a multiplayer game the requirement
    /// is "a player other than the goader", so it names no single seat unless exactly one non-goader
    /// opponent remains. The complete per-declaration enforcement lives in the attack validators.
    /// </remarks>
    public static PlayerId? ErzwungenesAngriffsziel(CardInstance creature, MatchState state)
    {
        if (!RequiresAttack(state, creature))
            return null;
        var goaders = Goaders(state, creature);
        var opponents = state.Players.Where(player => !player.HasLost && player.Id != creature.Controller)
            .Select(player => player.Id).ToList();
        if (opponents.Count == 1)
            return opponents[0];
        var allowed = opponents.Where(opponent => !goaders.Contains(opponent)).ToList();
        return allowed.Count == 1 ? allowed[0] : null;
    }

    /// <summary>
    /// Whether a goad restricts blocking. It does not (CR 701.15b); kept as an explicit query so
    /// callers do not infer a block prohibition from the status.
    /// </summary>
    public static bool MayBlock(CardInstance creature) => true;

    internal const string GoaderListPrefix = "magic.goad:by:";

    /// <summary>Goads a creature until the end of its controller's next turn, recording the goader when known.</summary>
    public static void Apply(CardInstance creature, int bisTurn, PlayerId goader = default)
    {
        if (!goader.IsValid)
        {
            // Legacy/unknown-source callers (and the unit-test status helpers): a second goad does
            // not extend the first and adds no second entry.
            if (creature.TurnBound.Any(e => string.Equals(e.Kind, Kind, StringComparison.Ordinal)))
                return;

            creature.TurnBound.Add(new TurnBoundEffect(Kind, null, bisTurn));
            return;
        }

        // CR 701.15d: the same player goading the creature again has no effect and does not extend it.
        if (Goaders(creature).Contains(goader))
            return;

        creature.TurnBound.Add(new TurnBoundEffect(Kind,
            GoaderListPrefix + goader.Value.ToString(CultureInfo.InvariantCulture), bisTurn));
    }

    /// <summary>The players who goaded this creature, as stored on its status entries.</summary>
    public static IReadOnlyCollection<PlayerId> Goaders(CardInstance creature)
    {
        var goaders = new HashSet<PlayerId>();
        foreach (var entry in creature.TurnBound)
        {
            if (entry.Kind != Kind)
                continue;
            ReadGoader(entry.Keyword, goaders);
        }
        return goaders;
    }

    /// <summary>The players whose goad effect currently applies to this creature, including attached goaded Auras.</summary>
    public static IReadOnlyCollection<PlayerId> Goaders(MatchState state, CardInstance creature)
    {
        var goaders = new HashSet<PlayerId>(Goaders(creature));
        foreach (var aura in GenericAura.GoadingAuras(state, creature))
            if (aura.Controller.IsValid)
                goaders.Add(aura.Controller);
        return goaders;
    }

    /// <summary>Whether this creature currently has a goad combat requirement (status or goaded Aura).</summary>
    public static bool RequiresAttack(MatchState state, CardInstance creature) =>
        IsGoaded(creature) || GenericAura.GoadingAuras(state, creature).Any();

    private static void ReadGoader(string? keyword, HashSet<PlayerId> into)
    {
        if (keyword is null)
            return;
        if (keyword.StartsWith(UndercityRules.Goader, StringComparison.Ordinal))
        {
            if (int.TryParse(keyword[UndercityRules.Goader.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var undercity))
                into.Add(new PlayerId(undercity));
            return;
        }
        if (!keyword.StartsWith(GoaderListPrefix, StringComparison.Ordinal))
            return;
        foreach (var part in keyword[GoaderListPrefix.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                into.Add(new PlayerId(value));
    }

    /// <summary>The printed sentence, for logs and card views.</summary>
    public static string Describe() => "is goaded until end of the controller's next turn";

    /// <summary>Whether a printed "is goaded" clause is one this reader answers.</summary>
    public static bool IsThis(string sentence) =>
        sentence.Contains("is goaded", StringComparison.OrdinalIgnoreCase);

}

/// <summary>
/// "Goad target creature", "Goad each creature", "Goad all creatures you don't control" - the printed
/// sentences that put a goad on something.
/// </summary>
/// <remarks>
/// <para>
/// A goad is a status, reached by an effect instead of by an aura. The effect chooses its target (or its
/// group) as the sentence says: a single targeted creature, all opposing creatures, the creatures of a
/// target player, or the creatures of the event's player.
/// </para>
/// </remarks>
public sealed partial class GoadEffect : EffectComponent
{
    private readonly TargetScope _scope;

    private GoadEffect(TargetScope scope, bool mitKontrollwechsel, string? targetSubject = null, bool prohibitBlockUntilNextTurn = false)
    {
        _scope = scope;
        KontrollwechselErlaubt = mitKontrollwechsel;
        TargetSubject = targetSubject;
        ProhibitBlockUntilNextTurn = prohibitBlockUntilNextTurn;
    }

    /// <summary>Whether the sentence says "that player controls" (ownership restriction handled by the target spec).</summary>
    public bool KontrollwechselErlaubt { get; }

    /// <summary>The printed target subject after "target", e.g. "creature" or "creature an opponent controls".</summary>
    internal string? TargetSubject { get; }

    /// <summary>"... Until your next turn, those creatures can't block." (Taunt from the Rampart).</summary>
    internal bool ProhibitBlockUntilNextTurn { get; }

    internal GoadEffect WithBlockUntilNextTurn() => new(_scope, KontrollwechselErlaubt, TargetSubject, prohibitBlockUntilNextTurn: true);

    public override string Id => $"goad:{_scope}{(KontrollwechselErlaubt ? "+ctl" : string.Empty)}{(ProhibitBlockUntilNextTurn ? ":block" : string.Empty)}";

    public override string Describe() => _scope switch
    {
        TargetScope.Target => "goad target creature",
        TargetScope.TargetPlayer => "goad each creature target player controls",
        TargetScope.EventPlayer => "goad each creature that player controls",
        _ => "goad each creature your opponents control",
    };

    public override void Resolve(EffectContext ctx)
    {
        var ziele = _scope switch
        {
            TargetScope.Target => ctx.Targets
                .Where(t => t.IsValid)
                .Select(t => ctx.State.Cards.Get(t))
                .Where(c => c.Zone.Kind == ZoneKind.Battlefield)
                .ToList(),

            TargetScope.TargetPlayer => ctx.PlayerTargetOrNull(0) is { } chosen
                ? ctx.State.Battlefields.Where(c => c.Controller == chosen.Id).ToList()
                : [],

            TargetScope.EventPlayer => ctx.Resolution.EventController is { Player.IsValid: true } witness
                && ctx.State.TryGetPlayer(witness.Player, out var eventPlayer) && !eventPlayer.HasLost
                ? ctx.State.Battlefields.Where(c => c.Controller == witness.Player).ToList()
                : [],

            // "bis zum Ende des naechsten Zugs des Controllers" - und der Controller ist fuer
            // jedes Wesen ein anderer. Ein gemeinsames Ziel fuer alle waere bei einem Board mit
            // zwei Gegnern um einen Zug zu kurz, und die Karte haelt eine Kreatur kuerzer, als sie
            // druckt.
            _ => ctx.State.Battlefields
                .Where(c => c.Controller != ctx.Controller)
                .ToList(),
        };

        var goaded = 0;

        var nextTurnExpires = DelayedTurns.NextTurnNumberOf(ctx.State, ctx.Controller) - 1;
        foreach (var creature in ziele)
        {
            Goad.Apply(creature, nextTurnExpires, ctx.Controller);
            if (ProhibitBlockUntilNextTurn)
            {
                var block = new TurnBoundEffect(CannotBlockUntilEndOfTurnEffect.Kind, null, nextTurnExpires);
                if (!creature.TurnBound.Contains(block)) creature.TurnBound.Add(block);
            }
            goaded++;
        }

        ctx.Log(goaded == 0
            ? $"{ctx.Controller} goads nothing."
            : $"{ctx.Controller} goads {goaded} creature(s).");
    }

    /// <summary>Which creatures a goad sentence names.</summary>
    private enum TargetScope
    {
        /// <summary>"Goad target creature" - named, chosen by the player.</summary>
        Target = 0,

        /// <summary>"Goad each/all creature(s) your opponents control" or "you don't control".</summary>
        EachOpposing = 1,

        /// <summary>"Goad each/all creature(s) target player controls."</summary>
        TargetPlayer = 2,

        /// <summary>"Goad each/all creature(s) that player controls." (the trigger's event player).</summary>
        EventPlayer = 3,
    }

    [GeneratedRegex(@"\AGoad target (?<subject>creature(?: (?:that player|defending player|an opponent) controls| you don't control)?)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetCreature();

    [GeneratedRegex(@"\AGoad (?:each|all) creatures? (?:your opponents control|you don't control)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EachOpposing();

    [GeneratedRegex(@"\AGoad (?:each|all) creatures? target player controls\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerControls();

    [GeneratedRegex(@"\AGoad (?:each|all) creatures? that player controls\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EventPlayerControls();

    /// <summary>
    /// Reads a goad sentence, or null when it is not one.
    /// </summary>
    /// <remarks>
    /// Refuses "goads an opponent's creature" as a separate form rather than treating it as the
    /// target form: the sentence names whose creature, and a reader that drops the owner would
    /// let a player goad their own creature by naming the wrong seat. Where the printed sentence
    /// restricts the target to a controller, the restriction is kept and checked.
    /// </remarks>
    public static GoadEffect? Read(string sentence)
    {
        var text = sentence.Trim().TrimEnd('.').Trim();

        if (!text.Contains("goad", StringComparison.OrdinalIgnoreCase))
            return null;

        // "is goaded" ist der Zustand, nicht der Effekt, der ihn erzeugt.
        if (Goad.IsThis(text))
            return null;

        var controls = text.Contains("that player controls", StringComparison.OrdinalIgnoreCase);

        if (TargetCreature().Match(text) is { Success: true } target)
            return new GoadEffect(TargetScope.Target, controls, target.Groups["subject"].Value.ToLowerInvariant());
        if (EachOpposing().IsMatch(text))
            return new GoadEffect(TargetScope.EachOpposing, controls);
        if (TargetPlayerControls().IsMatch(text))
            return new GoadEffect(TargetScope.TargetPlayer, controls);
        if (EventPlayerControls().IsMatch(text))
            return new GoadEffect(TargetScope.EventPlayer, controls);
        return null;
    }

    /// <summary>Whether this sentence needs a target chosen before it resolves.</summary>
    public bool NeedsTarget => _scope == TargetScope.Target;

    /// <summary>Whether this sentence targets a player to goad that player's creatures.</summary>
    internal bool NeedsPlayerTarget => _scope == TargetScope.TargetPlayer;
}

/// <summary>
/// "Enchanted creature gets +2/+2 and is goaded" - the aura half of the goad (CR 701.15).
/// </summary>
/// <remarks>
/// <para>
/// A static effect on the aura, so the goad lives and dies with the aura. Not a status written onto
/// the host once: the host can be unenchanted by an effect that moves the aura, and CR 704.5f takes
/// the whole aura's rules with it. A goad stored on the host would survive its own aura leaving the
/// battlefield, and a creature would go on attacking because of a card that is no longer there.
/// </para>
/// <para>
/// <b>The turn number is read at resolve time, not stored.</b> "Until your next turn" is measured
/// from when the goad is applied, and the aura applies it on every re-attachment - so an aura that
/// bounces and returns gives a fresh goad, which is what the card says and what a stored number
/// from the first attachment would not do.
/// </para>
/// </remarks>
public sealed class GoadedAuraEffect : EffectComponent
{
    public override string Id => "goaded_aura";

    public override string Describe() => "the enchanted creature is goaded until end of the controller's next turn";

    /// <summary>Nothing to do: the rule holds while the Aura is attached and is read from the board (CR 611.3a).</summary>
    public override void Resolve(EffectContext ctx) { }

    /// <summary>
    /// Whether this aura is currently goading its host.
    /// </summary>
    public static bool IsGoading(MatchState state, CardInstanceId aura, CardInstanceId host) =>
        IsGoadingAura(state, aura) && Goad.IsGoaded(state.Cards.Get(host));

    /// <summary>Whether this aura prints a goad, regardless of whether the host has one.</summary>
    public static bool IsGoadingAura(MatchState state, CardInstanceId aura) =>
        MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(aura)).Any(e => e is GoadedAuraEffect);
}

/// <summary>"each other creature that's attacking one of your opponents gets +N/+N until end of
/// turn" (Martial Impetus): the other attacking creatures of the enchanted creature's controller
/// get the boost; the enchanted creature itself does not.</summary>
internal sealed class OtherAttackersBoostEffect(int power, int toughness) : EffectComponent
{
    public override string Id => FormattableString.Invariant($"other-attackers-boost:{power:+#;-#}/{toughness:+#;-#}");
    public override string Describe() => FormattableString.Invariant(
        $"each other creature that's attacking one of your opponents gets {power:+#;-#;0}/{toughness:+#;-#;0} until end of turn");

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { AttachedTo: { } hostId }
            || context.State.Cards.TryGet(hostId) is not { } host
            || context.State.PhaseContext is not MagicCombatContext combat) return;
        var boost = new ModifyStatsEffect(power, toughness, "until end of turn");
        foreach (var card in context.State.Battlefields
                     .Where(card => card.Id != host.Id && card.Controller == host.Controller && card.IsAttacking
                         && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                         && combat.DefenderOf(card.Id) != context.Controller).ToArray())
            boost.ApplyTo(context, card);
    }
}
