// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Teamwork N (Marvel Super Heroes): "As an additional cost to cast this spell, you may tap any
/// number of creatures you control with total power N or more." Tapping the creatures is announced
/// with the cast (magic.teamwork mode, the creatures as chosen cost cards, tapped at payment like
/// Conspire's); the spell is then tagged cast-using-teamwork for its resolution. The minimal
/// sufficient set (largest powers first) is the one offered.
/// </summary>
internal static partial class Teamwork
{
    internal const string Choice = "magic.teamwork";
    internal const string Tag = "magic.cast-using-teamwork";

    [GeneratedRegex(@"\ATeamwork (?<n>\d+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static int? PowerOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match
                && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var power)
                && power > 0)
                return power;
        return null;
    }

    internal static bool Has(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery)) && PowerOf(definition) is not null;

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    /// <summary>Whether this spell card instance was cast using teamwork (its payment-time tag).</summary>
    internal static bool CastUsing(MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source) is { } card && card.Tags.Contains(Tag);

    internal static Func<MatchState, CardInstance, bool> Holds =>
        (state, source) => source.Tags.Contains(Tag);

    internal static Func<MatchState, CardInstance, bool> HoldsNot =>
        (state, source) => !source.Tags.Contains(Tag);

    /// <summary>The smallest sufficient set of untapped creatures for the teamwork cost (largest powers first), or null.</summary>
    internal static IReadOnlyList<CardInstanceId>? ChosenSet(MatchState state, PlayerId player, int needed)
    {
        var chosen = new List<CardInstanceId>();
        var total = 0;
        foreach (var creature in state.Battlefields
                     .Where(card => card.Controller == player && !card.IsTapped
                         && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
                     .Select(card => (Id: card.Id, Power: Math.Max(0, MagicRules.PowerOf(state, card))))
                     .OrderByDescending(creature => creature.Power).ToList())
        {
            if (total >= needed) break;
            chosen.Add(creature.Id);
            total += creature.Power;
        }
        return total >= needed && chosen.Count > 0 ? chosen : null;
    }
}

public sealed partial class MagicRules
{
    private string? TeamworkError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var definition = state.Cards.GetDefinition(source);
        if (Teamwork.PowerOf(definition) is not { } needed)
            return "This spell has no teamwork cost.";
        if (chosen.Count == 0 || chosen.Distinct().Count() != chosen.Count)
            return $"Teamwork taps creatures you control with total power {needed} or more.";
        var total = 0;
        foreach (var id in chosen)
        {
            if (id == source || state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } card
                || card.Controller != player || !HasCurrentType(state, id, MagicCardTypes.Creature))
                return $"Teamwork taps untapped creatures you control with total power {needed} or more.";
            total += Math.Max(0, PowerOf(state, card));
        }
        return total >= needed ? null : $"Teamwork taps creatures you control with total power {needed} or more.";
    }

    // A teamwork variant beside every plain cast offer: the smallest sufficient set of creatures,
    // largest powers first.
    private IEnumerable<LegalAction> WithTeamworkOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            yield return offer;
            if (offer.Action is not PlayCardAction { ChosenModes.Count: 0, ChosenCostCards.Count: 0 } play || state.Cards.TryGet(play.Card) is null
                || Teamwork.PowerOf(state.Cards.GetDefinition(play.Card)) is not { } needed) continue;
            var chosen = Teamwork.ChosenSet(state, play.Player, needed);
            if (chosen is null) continue;
            var paid = play with { ChosenModes = [Teamwork.Choice], ChosenCostCards = chosen };
            if (Validate(state, paid).Accepted)
                yield return offer with { Action = paid, Label = offer.Label + " (teamwork)" };
        }
    }

    // The teamwork creatures are tapped with the casting costs; the spell is tagged cast-using-teamwork.
    private bool PayTeamworkTap(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is not { } entry
            || !Teamwork.IsChosen(entry.Resolution.ChosenModes)) return false;
        var creatures = cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false }).ToArray();
        foreach (var id in creatures) runtime.Tap(id);
        if (creatures.Length > 0) state.Cards.Get(source).Tags.Add(Teamwork.Tag);
        return true;
    }
}

/// <summary>An amount that is one number normally and another when the spell was cast using teamwork.</summary>
internal sealed record TeamworkAmountValue(int Normal, int Teamwork) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        TeamworkAmountValue.CastUsing(state, resolution) ? Teamwork : Normal;

    public string Describe() => $"{Normal} ({Teamwork} with teamwork)";

    internal static bool CastUsing(MatchState state, AbilityResolution resolution) =>
        resolution.Source.IsValid && global::TCGEngine.Games.Magic.Teamwork.CastUsing(state, resolution.Source);
}

/// <summary>Cruel Alliance: exile a small creature; with teamwork exile any creature and gain 3 life.</summary>
internal sealed class TeamworkExileEffect : EffectComponent
{
    public override string Id => "teamwork-exile";
    public override string Describe() => "exile target creature (with teamwork: any creature, and you gain 3 life)";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var teamwork = Teamwork.CastUsing(context.State, context.Resolution.Source);
        var manaValue = MagicPermanentManaValue.OfDefinition(context.State.Cards.GetDefinition(target.Id));
        if (!teamwork && manaValue > 3) return;
        context.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Exile, target.Owner));
        if (teamwork) context.Runtime.GainLife(context.Controller, 3);
    }
}

/// <summary>Too Evil to Stay Dead: return a creature card with mana value 4 or less from your
/// graveyard to the battlefield; with teamwork, any creature card instead.</summary>
internal sealed class TeamworkReturnGraveyardEffect : EffectComponent
{
    public override string Id => "teamwork-return-graveyard";
    public override string Describe() => "return the chosen creature card to the battlefield";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Graveyard } target) return;
        var teamwork = Teamwork.CastUsing(context.State, context.Resolution.Source);
        var manaValue = MagicPermanentManaValue.OfDefinition(context.State.Cards.GetDefinition(target.Id));
        if (!teamwork && manaValue > 4) return;
        context.Runtime.MoveCard(target.Id, ZoneId.Battlefield);
    }
}
