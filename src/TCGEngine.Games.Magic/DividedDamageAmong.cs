// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ deals 4 damage divided as you choose among any number of targets." / "... among one, two, or three target creatures."
/// (CR 601.2d, 115.3): the targets are chosen and the damage is divided as the spell is cast. A recipient is named once per
/// point of damage it is assigned, so the cast action carries the whole division: the number of entries equals the amount,
/// the number of distinct recipients is at most <see cref="MaxRecipients"/>, and every recipient gets at least one.
/// </summary>
public sealed class DividedDamageAmongSpec : ITargetSpec
{
    private readonly DamageTargetSpec _damage;
    private readonly Func<MatchState, CardInstance, PlayerId, bool>? _filter;
    private readonly string _description;

    internal DividedDamageAmongSpec(int amount, int maxRecipients, bool players, bool creaturesOnly,
        Func<MatchState, CardInstance, PlayerId, bool>? filter, string description)
    {
        Amount = amount;
        MaxRecipients = maxRecipients;
        Players = players;
        _damage = new DamageTargetSpec(creaturesOnly);
        _filter = filter;
        _description = description;
    }

    internal int Amount { get; }
    internal int MaxRecipients { get; }
    internal bool Players { get; }

    public string Describe() => _description;

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        _damage.GetLegalTargets(state, chooser).Where(id => _filter is null || _filter(state, state.Cards.Get(id), chooser)).ToArray();

    internal bool IsLegalPermanentTarget(MatchState state, CardInstanceId id, PlayerId chooser) =>
        _damage.IsLegalPermanentTarget(state, id, chooser) && (_filter is null || _filter(state, state.Cards.Get(id), chooser));

    internal IReadOnlyList<PlayerId> GetLegalPlayerTargets(MatchState state, PlayerId chooser) =>
        Players ? _damage.GetLegalPlayerTargets(state, chooser) : [];

    /// <summary>Whether the chosen entries are one legal division (shape only; the caller checks each recipient).</summary>
    internal bool HasDivisionShape(IReadOnlyList<CardInstanceId> cards, IReadOnlyList<PlayerId> players) =>
        cards.Count + players.Count == Amount
        && cards.Distinct().Count() + players.Distinct().Count() is var distinct && distinct >= 1 && distinct <= MaxRecipients
        && (Players || players.Count == 0);
}

/// <summary>Deals each recipient of a <see cref="DividedDamageAmongSpec"/> one damage per entry naming it (CR 601.2d).</summary>
internal sealed class DividedDamageAmongEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"divided-damage-among:{Amount}";
    public override string Describe() => $"deal {Amount} damage divided as you choose among the targets";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.Ability.Targets is not [DividedDamageAmongSpec spec]) return;
        // CR 608.2b: an illegal recipient is not dealt its share; the others still are.
        foreach (var group in context.Resolution.Targets.GroupBy(id => id))
        {
            if (context.State.Cards.TryGet(group.Key) is not { Zone.Kind: ZoneKind.Battlefield }
                || !spec.IsLegalPermanentTarget(context.State, group.Key, context.Controller)) continue;
            MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime, context.Resolution.Source, group.Key, group.Count(), Describe());
        }
        foreach (var group in context.Resolution.PlayerTargets.GroupBy(id => id))
        {
            if (!context.State.TryGetPlayer(group.Key, out var player) || player.HasLost) continue;
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, group.Key, group.Count()));
        }
    }
}

internal static partial class DividedDamageAmong
{
    [GeneratedRegex(@"\A(?<who>.+?) deals (?<n>\d+) damage divided as you choose among (?<count>any number of|one, two, or three|one or two) (?<what>targets|target (?<subject>[^.]+?))\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    /// <summary>The spec and effect of a whole divided-damage sentence, or null.</summary>
    internal static (DividedDamageAmongSpec Spec, IEffect Effect)? Read(string sentence, string name)
    {
        if (Sentence().Match(sentence.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who != "This spell" && who != "it" && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        if (!int.TryParse(match.Groups["n"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                out var amount) || amount is < 2 or > 12) return null;
        var max = match.Groups["count"].Value switch
        {
            "one or two" => 2,
            "one, two, or three" => 3,
            _ => amount,
        };
        var description = $"{amount} damage divided as you choose among {match.Groups["count"].Value} {match.Groups["what"].Value}";
        if (!match.Groups["subject"].Success)
            return (new DividedDamageAmongSpec(amount, max, true, false, null, description), new DividedDamageAmongEffect(amount));
        var subject = match.Groups["subject"].Value;
        var players = false;
        var creaturesOnly = true;
        foreach (var (suffix, withPlayers) in new[] { (" and/or players", true), (" and/or planeswalkers", false) })
        {
            var at = subject.IndexOf(suffix, StringComparison.Ordinal);
            if (at < 0) continue;
            subject = subject[..at] + subject[(at + suffix.Length)..];
            if (withPlayers) players = true; else creaturesOnly = false;
        }
        // "attacking creatures", "creatures with flying", "white and/or blue creatures", "creatures your opponents control".
        if (!subject.Contains("creatures", StringComparison.Ordinal)) return null;
        var singular = subject.Replace("creatures", "creature", StringComparison.Ordinal).Replace(" and/or ", " or ", StringComparison.Ordinal);
        Func<MatchState, CardInstance, PlayerId, bool>? filter = null;
        if (singular != "creature")
        {
            if (PermanentSubject.Read(singular) is not { } fits) return null;
            filter = (state, card, chooser) => fits(state, card, chooser);
        }
        return (new DividedDamageAmongSpec(amount, max, players, creaturesOnly, filter, description), new DividedDamageAmongEffect(amount));
    }
}
