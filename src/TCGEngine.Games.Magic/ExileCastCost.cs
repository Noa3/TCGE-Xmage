// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast this spell, exile a creature card from your graveyard."
/// (Weigh Down): a mandatory additional cost - the exiled card is a chosen cost card, exiled
/// from the graveyard when the cost is paid (MagicRules.PayCastingCardCosts). Offers announce
/// the exile choice instead of the plain cast (magic.exile-cost).
/// </summary>
internal static partial class ExileCastCost
{
    internal const string Choice = "magic.exile-cost";

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), exile a creature card from your graveyard\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    internal static bool Of(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field, definition.Name));

    internal static bool IsLine(string line, string name)
    {
        var trimmed = line.Trim();
        return LineRegex().Match(trimmed) is { Success: true } match
            && (match.Groups["who"].Value == "this spell" || match.Groups["who"].Value == name);
    }

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Contains(Choice);

    /// <summary>Whether this graveyard card can be exiled for the cost (a creature card in your graveyard).</summary>
    internal static bool IsEligible(MatchState state, PlayerId player, CardInstanceId source, CardInstanceId id) =>
        id != source && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card && card.Owner == player
        && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature);

    private const string PowerPrefix = "magic.exiled-power:";

    /// <summary>The power captured for the exiled creature card on this resolution (0 when none).</summary>
    internal static int ExiledPower(MatchState state, AbilityResolution resolution) =>
        state.TryGetPlayer(resolution.Controller, out var player) ? player.Resources[string.Create(CultureInfo.InvariantCulture, $"{PowerPrefix}{resolution.Id.Value}")] : 0;

    /// <summary>Captures the exiled card's power on the cast's resolution, before it leaves the graveyard.</summary>
    internal static void Capture(MatchState state, AbilityResolution resolution, CardInstance exiled) =>
        state.Player(resolution.Controller).Resources.Set(
            string.Create(CultureInfo.InvariantCulture, $"{PowerPrefix}{resolution.Id.Value}"),
            MagicRules.PowerOf(state, exiled));
}

public sealed partial class MagicRules
{
    private string? ExileCostError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        chosen.Count == 1 && ExileCastCost.IsEligible(state, player, source, chosen[0])
            ? null : "Exile a creature card from your graveyard as the additional cost.";

    // One offer per creature card in the player's graveyard that can be exiled for the cost.
    private IEnumerable<LegalAction> ExileCastOffers(MatchState state, PlayCardAction play)
    {
        var definition = state.Cards.GetDefinition(play.Card);
        if (!ExileCastCost.Of(definition)) yield break;
        foreach (var exiledCard in state.Zone(ZoneId.Of(ZoneKind.Graveyard, play.Player)).Order
                     .Where(candidate => ExileCastCost.IsEligible(state, play.Player, play.Card, candidate)))
        {
            var exileCast = play with { ChosenModes = [.. play.ChosenModes, ExileCastCost.Choice], ChosenCostCards = [exiledCard] };
            if (Validate(state, exileCast).Accepted)
                yield return new LegalAction(exileCast, $"Cast {definition.Name} (exile a creature card)", definition.Name);
        }
    }
}

/// <summary>The captured exiled creature card's power as an amount ("deals damage equal to the
/// exiled card's power", Corpse Lunge / Corpse Explosion).</summary>
internal sealed record ExiledPowerAmount : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => ExileCastCost.ExiledPower(state, resolution);
    public string Describe() => "the exiled card's power";
}

/// <summary>Deals the computed damage to each creature and each planeswalker on the battlefield
/// (Corpse Explosion; snapshot first, since lethal damage removes permanents mid-sweep).</summary>
internal sealed class DamageEachCreatureAndPlaneswalkerEffect(IDynamicValue amount, bool opponentsOnly = false,
    bool includeBattles = false) : EffectComponent
{
    internal bool OpponentsOnly { get; } = opponentsOnly;
    internal bool IncludeBattles { get; } = includeBattles;
    public override string Id => string.Create(CultureInfo.InvariantCulture,
        $"damage_each_creature_and_planeswalker:{amount.Describe()}{(OpponentsOnly ? ":opponents" : "")}{(IncludeBattles ? ":battles" : "")}");
    public override string Describe() => $"deal {amount.Describe()} damage to each creature and each planeswalker"
        + (IncludeBattles ? " and each battle" : "") + (OpponentsOnly ? " your opponents control" : "");

    public override void Resolve(EffectContext ctx)
    {
        var computed = amount.Amount(ctx.State, ctx.Resolution);
        if (computed <= 0) return;
        var opponents = OpponentsOnly
            ? ctx.State.OpponentsOf(ctx.Controller).Select(player => player.Id).ToHashSet()
            : null;
        var victims = ctx.State.Battlefields
            .Where(c => (MagicRules.HasCurrentType(ctx.State, c.Id, MagicCardTypes.Creature)
                    || MagicRules.HasCurrentType(ctx.State, c.Id, MagicCardTypes.Planeswalker)
                    || IncludeBattles && MagicRules.HasCurrentType(ctx.State, c.Id, MagicCardTypes.Battle))
                && (opponents is null || opponents.Contains(c.Controller)))
            .Select(c => c.Id).ToList();
        var sourceName = ctx.State.Cards.TryGet(ctx.Resolution.Source) is { } source
            ? ctx.State.Cards.GetDefinition(source.DefinitionId).Name : "spell";
        var affected = MagicRules.DealSourceDamageToPermanents(ctx.State, ctx.Runtime,
            ctx.Resolution.Source, victims, computed, sourceName);
        if (affected > 0) ctx.Log($"{affected} permanent(s) were dealt damage.");
    }
}
