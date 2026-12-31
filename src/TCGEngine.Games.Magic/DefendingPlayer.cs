// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "defending player" in a combat trigger body (CR 506.2, 508.5): the player the current combat is aimed at, read from the combat
/// context when the instruction resolves. Outside combat there is no defending player and these instructions do nothing.
/// </summary>
/// <remarks>
/// With several defending players (CR 802.2a, 805.10e) "defending player" in an ability of an attacking creature, or in an
/// ability about one (its event object), is the player that creature attacks - or attacked before it left combat.
/// <see cref="Of(EffectContext)"/> reads it so; in a combat with one defending player that is the same player for every creature.
/// </remarks>
internal static partial class DefendingPlayer
{
    /// <summary>The defending player of the ability being resolved or targeted right now, set by <see cref="For"/>.</summary>
    [ThreadStatic] private static PlayerId? _scoped;

    /// <summary>
    /// The defending player: the one the ability being resolved or targeted refers to when an attack is aimed at several
    /// players (<see cref="For"/>), otherwise the combat's defending player.
    /// </summary>
    internal static PlayerId? Of(MatchState state)
    {
        if (_scoped is { } scoped)
            return state.TryGetPlayer(scoped, out var chosen) && !chosen.HasLost ? scoped : null;
        return state.PhaseContext is MagicCombatContext { DefendingPlayer: var defending } && defending.IsValid
            && state.TryGetPlayer(defending, out var player) && !player.HasLost ? defending : null;
    }

    /// <summary>
    /// CR 802.2a: while an ability of an attacking creature - or one about it, its event object, or one of the Equipment or
    /// Aura attached to it - is resolved or has its targets chosen, "defending player" (<see cref="Of(MatchState)"/>, and with
    /// it every "... defending player controls" subject) is the player that creature attacks. Only an attack aimed at several
    /// players needs this; any other combat has one defending player and gets no scope (null).
    /// </summary>
    internal static IDisposable? For(MatchState state, CardInstanceId source, CardInstanceId? eventObject)
    {
        if (state.PhaseContext is not MagicCombatContext { IsSplitAttack: true } combat
            || AttackingCreatureOf(state, combat, source, eventObject) is not { } creature)
            return null;
        return new Scope(combat.DefenderOf(creature));
    }

    private sealed class Scope : IDisposable
    {
        private readonly PlayerId? _previous = _scoped;
        private bool _disposed;

        internal Scope(PlayerId defending) => _scoped = defending;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scoped = _previous;
        }
    }

    /// <summary>
    /// The defending player for a resolving ability (CR 802.2a, 805.10e): the player its event object - an attacking
    /// creature - or its source, when that is an attacking creature, attacks; otherwise the combat's defending player.
    /// </summary>
    internal static PlayerId? Of(EffectContext ctx)
    {
        if (ctx.State.PhaseContext is not MagicCombatContext combat) return null;
        var defending = AttackingCreatureOf(ctx.State, combat, ctx.Resolution.Source, ctx.Resolution.EventController?.Object) is { } creature
            ? combat.DefenderOf(creature) : combat.DefendingPlayer;
        return defending.IsValid && ctx.State.TryGetPlayer(defending, out var player) && !player.HasLost ? defending : null;
    }

    // The event object when it is an attacking creature, else the source when it is one, else - in an attack aimed at several
    // players - the attacking creature the source (an Equipment or Aura) is attached to ("whenever equipped creature attacks").
    private static CardInstanceId? AttackingCreatureOf(MatchState state, MagicCombatContext combat, CardInstanceId source, CardInstanceId? eventObject)
    {
        if (eventObject is { IsValid: true } subject && Declared(combat, subject)) return subject;
        if (Declared(combat, source)) return source;
        return combat.IsSplitAttack && state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host } && Declared(combat, host)
            ? host : null;
    }

    // Attacking now, or recorded with the player it attacked before it left combat (CR 802.2a).
    private static bool Declared(MagicCombatContext combat, CardInstanceId id) =>
        id.IsValid && (combat.Attackers.Contains(id) || combat.AttackedPlayers?.ContainsKey(id.Value) == true);

    [GeneratedRegex(@"\Adefending player (?:(?<verb>loses) (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) life|(?<verb>mills) (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?|puts the top (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards of (?:their|his or her) library into (?:their|his or her) graveyard|(?<verb>discards) (?<n>a|one|two|three) cards?|gets (?<n>a|one|two|three|\d+) (?<verb>poison) counters?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlayerClause();

    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage to defending player\z", RegexOptions.CultureInvariant)]
    private static partial Regex DamageClause();

    private static int? Number(string word) => word switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
        "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 100 ? n : null,
    };

    /// <summary>The defending-player instruction of a trigger body clause, or null.</summary>
    internal static IEffect? Read(string clause, string cardName)
    {
        if (PlayerClause().Match(clause) is { Success: true } player && Number(player.Groups["n"].Value) is { } n)
        {
            var verb = player.Groups["verb"].Value;
            if (verb.Length == 0) verb = "mills"; // "puts the top ... into their graveyard"
            return verb == "discards" ? new DiscardEffect(n, DefendingPlayerEffect.Whom) : new DefendingPlayerEffect(verb, n);
        }
        if (DamageClause().Match(clause) is { Success: true } damage
            && damage.Groups["who"].Value is var who && (who == cardName || who is "it" or "this creature" or "~"
                || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')])
            && int.TryParse(damage.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0)
            return new DefendingPlayerEffect("damage", amount);
        if (clause == "defending player may draw a card") return new DefendingPlayerMayDrawEffect();
        return null;
    }
}

/// <summary>Defending player loses life, mills, gets poison counters, or is dealt damage by the source.</summary>
internal sealed class DefendingPlayerEffect(string verb, int amount) : EffectComponent
{
    internal const string Whom = "defending player";
    internal string Verb { get; } = verb;
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"defending-player:{Verb}:{Amount}");
    public override string Describe() => Verb switch
    {
        "loses" => $"defending player loses {Amount} life",
        "mills" => $"defending player mills {Amount}",
        "poison" => $"defending player gets {Amount} poison counter(s)",
        _ => $"this deals {Amount} damage to defending player",
    };

    public override void Resolve(EffectContext ctx)
    {
        if (DefendingPlayer.Of(ctx) is not { } player) return;
        switch (Verb)
        {
            case "loses": ctx.Runtime.LoseLife(player, Amount); break;
            case "poison": PoisonDamage.Give(ctx.State, ctx.Runtime, player, Amount); break;
            case "mills":
                var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(Amount).ToArray();
                if (cards.Length > 0) ctx.Runtime.MillCardsTogether(player, cards);
                break;
            default: ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, player, Amount)); break;
        }
    }
}

/// <summary>
/// "defending player may draw a card" (Sibilant Spirit, Harbor Guardian): the defending player answers a yes/no question
/// on resolution. The answer is routed through <see cref="MagicRules.ApplyDefendingPlayerMayDraw"/>.
/// </summary>
internal sealed class DefendingPlayerMayDrawEffect : EffectComponent
{
    private const string ChoicePrefix = "magic.defending-player-may-draw:";

    public override string Id => "defending-player-may-draw";
    public override string Describe() => "defending player may draw a card";

    internal static string KeyFor(AbilityResolution resolution) =>
        FormattableString.Invariant($"{ChoicePrefix}{resolution.Id.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(ChoicePrefix, StringComparison.Ordinal) == true;

    public override void Resolve(EffectContext ctx)
    {
        if (DefendingPlayer.Of(ctx) is not { } player || ctx.State.Player(player).HasLost) return;
        ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            "Defending player may draw a card. Do you want to?",
            [new DecisionOption("yes", "Draw a card."), new DecisionOption("no", "Do nothing.")],
            1, 1, KeyFor(ctx.Resolution)));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyDefendingPlayerMayDraw(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (answer.SelectedOptionIds is ["yes"] && !state.Player(request.Player).HasLost)
            runtime.DrawCard(request.Player, 1);
        return DecisionValidation.Ok;
    }
}
