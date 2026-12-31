// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "During each of your turns, you may play up to one permanent card of each permanent type from your graveyard. (If a card
/// has multiple permanent types, choose one as you play it.)" (Muldrotha, the Gravetide; the later wording "you may play a land
/// and cast a permanent spell of each permanent type from your graveyard" is the same permission, CR 305.1, 601.3). During its
/// controller's turn each graveyard permanent card with a type not yet used this turn is offered once per unused type, the
/// type riding on the play as <c>magic.muldrotha:&lt;Type&gt;</c>; the player picks the type of a card with several. The used
/// types are player resources keyed per type holding the turn they were used in (snapshotted with the player). A land is the
/// ordinary land play (land-play allowance and timing); a spell is recorded once it is cast (CR 601.2i), a land as it is played.
/// A card another permission already lets its owner play from the graveyard (Crucible of Worlds' lands) is not offered here.
/// </summary>
internal static class MuldrothaPermission
{
    internal const string Line = "During each of your turns, you may play up to one permanent card of each permanent type from your graveyard. (If a card has multiple permanent types, choose one as you play it.)";
    internal const string LineNoReminder = "During each of your turns, you may play up to one permanent card of each permanent type from your graveyard.";
    internal const string NewLine = "During each of your turns, you may play a land and cast a permanent spell of each permanent type from your graveyard.";
    internal const string ChoicePrefix = "magic.muldrotha:";
    private const string UsedPrefix = "magic.muldrotha-used:";

    private static readonly string[] PermanentTypes =
        [MagicCardTypes.Artifact, MagicCardTypes.Creature, MagicCardTypes.Enchantment, MagicCardTypes.Land, MagicCardTypes.Planeswalker, "Battle"];

    internal static bool IsLine(string line) => line.Trim() is Line or LineNoReminder or NewLine;

    internal static bool IsChoice(string choice) => choice.StartsWith(ChoicePrefix, StringComparison.Ordinal);

    internal static bool ActiveFor(MatchState state, PlayerId player) =>
        state.ActivePlayer == player
        && state.Battlefields.Any(card => card.Controller == player && !card.IsFaceDown && MagicRules.HasPrintedAbilities(card)
            && state.Cards.GetDefinition(card.Id).OracleText.Split('$').Any(IsLine));

    private static string UsedKey(string type) => UsedPrefix + type;

    internal static bool Used(MatchState state, PlayerId player, string type) =>
        state.Player(player).Resources[UsedKey(type)] == state.TurnNumber;

    /// <summary>The permanent types of this graveyard card still free this turn.</summary>
    internal static string[] FreeTypes(MatchState state, PlayerId player, CardInstanceId id)
    {
        var definition = state.Cards.GetDefinition(id);
        return [.. PermanentTypes.Where(type => definition.HasType(type) && !Used(state, player, type))];
    }

    internal static IEnumerable<CardInstanceId> Playable(MatchState state, PlayerId player)
    {
        if (!ActiveFor(state, player)) yield break;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order)
            if (state.Cards.TryGet(id) is { Owner: var owner } card && owner == player && FreeTypes(state, player, id).Length > 0
                && !OtherZoneLandPlays.Allows(state, card, player))
                yield return id;
    }

    internal static string? ChosenType(IReadOnlyList<string> modes) =>
        modes.FirstOrDefault(IsChoice) is { } chosen ? chosen[ChoicePrefix.Length..] : null;

    internal static bool Allows(MatchState state, CardInstance card, PlayerId player, IReadOnlyList<string> modes) =>
        card.Zone == ZoneId.Of(ZoneKind.Graveyard, player) && card.Owner == player
        && ChosenType(modes) is { } type && modes.Count(IsChoice) == 1
        && ActiveFor(state, player) && FreeTypes(state, player, card.Id).Contains(type);

    /// <summary>One offer per free type for a graveyard card only this permission lets its owner play.</summary>
    internal static IEnumerable<LegalAction> Expand(MatchState state, LegalAction offer)
    {
        if (offer.Action is not PlayCardAction play || play.ChosenModes.Any(IsChoice)
            || play.ChosenModes.Contains(Escape.Choice) || play.ChosenModes.Contains(Disturb.Choice)
            || state.Cards.TryGet(play.Card) is not { Zone.Kind: ZoneKind.Graveyard } card
            || !Playable(state, play.Player).Contains(card.Id))
        {
            yield return offer;
            yield break;
        }
        var types = FreeTypes(state, play.Player, card.Id);
        foreach (var type in types)
            yield return offer with
            {
                Action = play with { ChosenModes = [.. play.ChosenModes, ChoicePrefix + type] },
                Label = types.Length > 1 ? $"{offer.Label} (from your graveyard as {type.ToLowerInvariant()})" : $"{offer.Label} (from your graveyard)",
            };
    }

    /// <summary>Records the type a play from the graveyard used (a cast once it is complete, a land as it is played).</summary>
    internal static void Record(MatchState state, PlayerId player, ZoneId origin, IReadOnlyList<string> modes, IEffectRuntime runtime)
    {
        if (origin != ZoneId.Of(ZoneKind.Graveyard, player) || ChosenType(modes) is not { } type) return;
        state.Player(player).Resources.Set(UsedKey(type), state.TurnNumber);
        runtime.Log($"{player} uses Muldrotha's {type.ToLowerInvariant()} play this turn.");
    }
}
