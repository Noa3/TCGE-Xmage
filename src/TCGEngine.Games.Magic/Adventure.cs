// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Adventurer cards (CR 715): the permanent card may instead be cast as its Adventure (an instant or sorcery half printed
/// on the same card). A resolved Adventure is exiled "on an adventure", and its owner may later cast the permanent from
/// exile. The Adventure is cast through the selected-program contract (<c>ChosenModes = ["magic.adventure"]</c>).
/// </summary>
internal static class Adventure
{
    internal const string Choice = "magic.adventure";
    internal const string CastTag = "magic.adventure-cast";
    internal const string ExiledTag = "magic.on-adventure";
    internal const string SelectedKey = "magic.adventure.selected";

    private static readonly ConcurrentDictionary<string, XmageCard?> Halves = new(StringComparer.Ordinal);

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices is [Choice];

    internal static bool IsHalf(IReadOnlyList<string> types) => types.Contains("Adventure", StringComparer.Ordinal);

    internal static XmageCard? HalfOf(string? set, string? number) =>
        BundledMagicCatalogue.AdventureHalfLine(set, number) is { } line
            ? Halves.GetOrAdd(line, text => XmageCardText.Parse(text).FirstOrDefault()) : null;

    /// <summary>Whether this row is the permanent half of an Adventurer card (its partner is an Adventure).</summary>
    internal static bool IsAdventurer(string name, IReadOnlyList<string> types, string? set, string? number) =>
        !IsHalf(types) && MagicCardTypes.IsPermanent(types) && !types.Contains(MagicCardTypes.Land, StringComparer.Ordinal)
        && HalfOf(set, number) is { } half && half.Name != name;

    /// <summary>Whether this permanent row (a land too) shares its printing with an Adventure row of another name: the whole card is both rows.</summary>
    internal static bool HasAdventurePartner(string name, IReadOnlyList<string> types, string? set, string? number) =>
        !IsHalf(types) && MagicCardTypes.IsPermanent(types) && HalfOf(set, number) is { } half && half.Name != name;

    /// <summary>The card's characteristics as its Adventure (same id; the half's name, cost, types and text).</summary>
    internal static CardDefinition? FaceOf(CardDefinition main)
    {
        if (!IsAdventurer(main.Name, main.Types, main.SetCode, main.CollectorNumber) || HalfOf(main.SetCode, main.CollectorNumber) is not { } half)
            return null;
        var colors = XmageCatalogLoader.NormaliseColours(XmageCardText.ManaColorsOf(half.ManaCost));
        return new CardDefinition
        {
            Id = main.Id, Name = half.Name, OracleText = half.OracleText, RulesText = half.OracleText, Types = half.Types,
            PrintedManaCost = half.ManaCost, ManaValue = XmageCardText.GenericOf(half.ManaCost),
            ManaColors = Array.AsReadOnly(colors.ToArray()), SetCode = main.SetCode, CollectorNumber = main.CollectorNumber,
            Rarity = main.Rarity, RulesVersion = main.RulesVersion, LocalizedNames = main.LocalizedNames,
            Extra = new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>(main.Extra)
            {
                [SelectedKey] = JsonSerializer.SerializeToElement(true),
            }),
        };
    }

    /// <summary>The Adventure's complete spell program, under its own id ("&lt;card&gt;:adventure"), or null.</summary>
    internal static ActivatedAbility? ProgramOf(CardDefinition face, MagicMana.ManaCost cost) =>
        SpellInterpreter.Read(face, cost) is ActivatedAbility { Effects.Count: > 0 } program
        && !program.Targets.Any(target => target is DividedDamageTargetSpec)
        && program.Costs.All(item => item is MagicManaCost)
            ? new ActivatedAbility(face.Id + ":adventure", $"Cast {face.Name}", program.Costs, program.Targets, program.Effects, face.OracleText)
            : null;
}

public sealed partial class MagicCardPool
{
    private readonly Dictionary<string, (CardDefinition Face, ActivatedAbility Program)> _adventures = new(StringComparer.Ordinal);

    internal void RegisterAdventure(string id, CardDefinition face, ActivatedAbility program) => _adventures[id] = (face, program);

    internal (CardDefinition Face, ActivatedAbility Program)? AdventureOf(CardDefinition main) =>
        main.Extra.ContainsKey(Adventure.SelectedKey) ? null : AdventureEntry(main.Id);

    private (CardDefinition Face, ActivatedAbility Program)? AdventureEntry(string id) =>
        _adventures.TryGetValue(id, out var entry) ? entry : _inherited?.AdventureEntry(id);

    internal ActivatedAbility? SelectedAdventureProgram(CardDefinition definition) =>
        definition.Extra.ContainsKey(Adventure.SelectedKey) && AdventureEntry(definition.Id) is { } entry
        && ReferenceEquals(entry.Face, definition) ? entry.Program : null;

    private ICardAbility? FindAdventureStackAbility(string id, string text) =>
        id.EndsWith(":adventure", StringComparison.Ordinal) && AdventureEntry(id[..^":adventure".Length]) is { } entry
        && entry.Program.Id == id && entry.Program.Text == text ? entry.Program : null;

    internal void CopyAdventuresTo(MagicCardPool domain)
    {
        foreach (var pair in _adventures) domain._adventures[pair.Key] = pair.Value;
    }
}

public sealed partial class MagicRules
{
    // Adventures from hand, and the permanent halves of cards on an adventure from their owner's exile.
    private IEnumerable<LegalAction> GetAdventureActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            if (_pool.AdventureOf(state.Cards.GetDefinition(id)) is not { } adventure) continue;
            foreach (var target in EnumerateTargetCombinations(state, adventure.Program.Targets, Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [Adventure.Choice],
                    Targets = target.Cards, StackTargets = target.Stack, PlayerTargets = target.Players };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Cast {adventure.Face.Name} (Adventure)", adventure.Face.Name);
            }
        }
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Exile, player)).Order.ToArray())
        {
            if (state.Cards.Get(id) is not { } card || !card.Tags.Contains(Adventure.ExiledTag)) continue;
            var def = state.Cards.GetDefinition(id);
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Cast {def.Name} from exile", def.Name);
            }
        }
    }

    private static bool IsAdventureExileCast(CardInstance card, PlayerId player, IReadOnlyList<string> choices) =>
        card.Zone == ZoneId.Of(ZoneKind.Exile, player) && card.Owner == player && card.Tags.Contains(Adventure.ExiledTag) && choices.Count == 0;

    /// <summary>The Adventure characteristics of a card on the stack as its Adventure (CR 715.3b), or null.</summary>
    internal CardDefinition? AdventureFaceOnStack(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Stack }
        && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == id) is { } entry
        && Adventure.IsChosen(entry.Resolution.ChosenModes) && _pool.AdventureOf(state.Cards.GetDefinition(id)) is { } adventure
            ? adventure.Face : null;

    // CR 715.4: a resolving Adventure is exiled on an adventure instead of going to the graveyard.
    private bool ExileResolvedAdventure(MatchState state, CardInstance card, IEffectRuntime runtime)
    {
        if (!card.Tags.Remove(Adventure.CastTag)) return false;
        runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        if (state.Cards.TryGet(card.Id) is { Zone.Kind: ZoneKind.Exile } exiled) exiled.Tags.Add(Adventure.ExiledTag);
        return true;
    }

    private static void ForgetAdventure(MatchState state, CardInstanceId card, ZoneId from, ZoneId to)
    {
        if (state.Cards.TryGet(card) is not { } moved) return;
        if (from.Kind == ZoneKind.Stack) moved.Tags.Remove(Adventure.CastTag);
        if (from.Kind == ZoneKind.Exile) moved.Tags.Remove(Adventure.ExiledTag);
    }
}
