// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Jump-start (CR 702.133): an instant or sorcery may be cast from its owner's graveyard by paying its costs and discarding a card
/// in addition; cast this way it is exiled as it leaves the stack (the flashback exile, which every graveyard cast but escape
/// gets). The cast is the choice magic.jump-start with the discarded hand card as its chosen cost card.
/// </summary>
internal static partial class JumpStart
{
    internal const string Choice = "magic.jump-start";

    [GeneratedRegex(@"\AJump-start(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.OracleText.Contains("Jump-start", StringComparison.Ordinal) && definition.OracleText.Split('$').Any(IsLine);

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    /// <summary>The discard is one other card in the caster's hand.</summary>
    internal static string? DiscardError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        chosen is [var discard] && discard != source && state.Cards.TryGet(discard) is { } card
        && card.Zone == ZoneId.Of(ZoneKind.Hand, player) && card.Controller == player
            ? null : "A jump-start cast discards exactly one other card from your hand.";
}

/// <summary>
/// Retrace (CR 702.81): "You may cast this card from your graveyard by discarding a land card in addition to paying its other
/// costs." The cast is the choice magic.retrace with the discarded land as its chosen cost card; the spell is not exiled
/// afterwards.
/// </summary>
internal static partial class Retrace
{
    internal const string Choice = "magic.retrace";

    [GeneratedRegex(@"\ARetrace(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.OracleText.Contains("Retrace", StringComparison.Ordinal) && definition.OracleText.Split('$').Any(IsLine);

    /// <summary>The emblem sentence that grants retrace to a graveyard (Wrenn and Six).</summary>
    internal const string EmblemGrantText = "Instant and sorcery cards in your graveyard have retrace.";

    /// <summary>Printed retrace, or retrace granted by the player's emblem (CR 702.81, 114).</summary>
    internal static bool HasFor(MatchState state, CardDefinition definition, PlayerId player) =>
        Has(definition)
        || ((definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
            && state.Zone(ZoneId.Of(ZoneKind.CommandZone, player)).Order
                .Select(id => state.Cards.GetDefinition(id))
                .Any(emblem => emblem.OracleText.Trim() == EmblemGrantText));

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static string? DiscardError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        JumpStart.DiscardError(state, player, source, chosen) is null && state.Cards.GetDefinition(chosen[0]).HasType(MagicCardTypes.Land)
            ? null : "A retrace cast discards exactly one land card from your hand.";
}

public sealed partial class MagicRules
{
    private bool IsRetraceCast(MatchState state, CardInstance card, CardDefinition definition, PlayerId player, IReadOnlyList<string> choices) =>
        Retrace.IsChosen(choices) && card.Zone == ZoneId.Of(ZoneKind.Graveyard, player) && card.Owner == player && Retrace.HasFor(state, definition, player);

    // Graveyard casts for retrace: one offer per target combination and per distinct land card in hand.
    private IEnumerable<LegalAction> GetRetraceActions(MatchState state, PlayerId player)
    {
        var lands = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land))
            .GroupBy(id => state.Cards.Get(id).DefinitionId).Select(group => group.First()).ToArray();
        if (lands.Length == 0) yield break;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (!Retrace.HasFor(state, def, player) || !_pool.HasSpell(def.Id) || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                foreach (var land in lands)
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenModes = [Retrace.Choice], ChosenCostCards = [land] };
                    if (Validate(state, cast).Accepted)
                        yield return new LegalAction(cast, $"Retrace {def.Name} (discard {state.Cards.GetDefinition(land).Name})", def.Name);
                }
        }
    }

    private bool IsJumpStartCast(CardInstance card, CardDefinition definition, PlayerId player, IReadOnlyList<string> choices) =>
        JumpStart.IsChosen(choices) && card.Zone == ZoneId.Of(ZoneKind.Graveyard, player) && card.Owner == player && JumpStart.Has(definition);

    // Graveyard casts for jump-start: one offer per target combination and per distinct hand card to discard.
    private IEnumerable<LegalAction> GetJumpStartActions(MatchState state, PlayerId player)
    {
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
            .GroupBy(id => state.Cards.Get(id).DefinitionId).Select(group => group.First()).ToArray();
        if (hand.Length == 0) yield break;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (!JumpStart.Has(def) || !_pool.HasSpell(def.Id) || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                foreach (var discard in hand)
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenModes = [JumpStart.Choice], ChosenCostCards = [discard] };
                    if (Validate(state, cast).Accepted)
                        yield return new LegalAction(cast, $"Jump-start {def.Name} (discard {state.Cards.GetDefinition(discard).Name})", def.Name);
                }
        }
    }

    // The jump-start discard is paid with the other casting costs (CR 601.2h).
    private bool PayJumpStartDiscard(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is not { } entry
            || !JumpStart.IsChosen(entry.Resolution.ChosenModes) && !Retrace.IsChosen(entry.Resolution.ChosenModes) && !ConflagrateRecipe.IsChosen(entry.Resolution.ChosenModes)) return false;
        MagicCastingDiscardCosts.Pay(state, cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand }).ToArray(), runtime);
        return true;
    }

    // Escape and jump-start choose their own card costs; the spell program has none.
    private static IReadOnlyList<string>? OwnCardCostChoice(MatchState state, CardInstanceId source) =>
        state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is { } entry
        && IsOwnCardCostChoice(entry.Resolution.ChosenModes) ? entry.Resolution.ChosenModes : null;

    private static bool IsOwnCardCostChoice(IReadOnlyList<string>? modes) =>
        Escape.IsChosen(modes) || JumpStart.IsChosen(modes) || Retrace.IsChosen(modes) || ConflagrateRecipe.IsChosen(modes) || Casualty.IsChosen(modes)
        || Conspire.IsChosen(modes) || Teamwork.IsChosen(modes) || GiftCost.IsChosen(modes) || DiscardOrPay.IsDiscardChosen(modes) || CastSacrifice.IsChosen(modes) || CastReturn.IsChosen(modes) || CastTapOrPay.IsChosen(modes) || RevealCastCost.IsChosen(modes) || ExileCastCost.IsChosen(modes) || Kicker.IsKicked(modes) || Flare.IsChosen(modes) || FoilCast.IsChosen(modes) || Sneak.IsChosen(modes) || Emerge.CreatureIn(modes) is not null || WebSlinging.IsChosen(modes) || BorderpostAltCost.IsChosen(modes)
        || Bargain.IsChosen(modes);
}
