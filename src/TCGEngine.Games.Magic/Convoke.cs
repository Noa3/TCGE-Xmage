// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Convoke (CR 702.51), Improvise (CR 702.126) and Delve (CR 702.66): while casting, the caster may tap untapped creatures
/// (convoke) or artifacts (improvise) they control, or exile cards from their graveyard (delve); each pays for {1}, and a
/// convoking creature may instead pay for one mana of a color it has. The chosen cards are announced in
/// <c>ChosenModes</c> as <c>magic.convoke:&lt;id&gt;,&lt;id&gt;</c>, so validation, the reduced cost, replay and restore all
/// read one choice; MagicRules.SpellCostFor reduces the cost and the cards are tapped or exiled as the cast completes.
/// </summary>
internal static partial class Convoke
{
    internal const string Prefix = "magic.convoke:";

    internal enum Kind { None, Convoke, Improvise, Delve }

    [GeneratedRegex(@"\A(?<kind>Convoke|Improvise|Delve)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static Kind KindOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match) return Enum.Parse<Kind>(match.Groups["kind"].Value);
        return Kind.None;
    }

    internal static bool Has(CardDefinition definition) => KindOf(definition) != Kind.None;

    internal static bool IsChoice(string choice) => choice.StartsWith(Prefix, StringComparison.Ordinal);

    internal static string Choice(IEnumerable<CardInstanceId> creatures) =>
        Prefix + string.Join(",", creatures.Select(id => id.Value.ToString(CultureInfo.InvariantCulture)));

    internal static IReadOnlyList<CardInstanceId>? ChoiceOf(IReadOnlyList<string>? choices)
    {
        if (choices?.FirstOrDefault(IsChoice) is not { } choice) return null;
        var ids = new List<CardInstanceId>();
        foreach (var part in choice[Prefix.Length..].Split(','))
            if (long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > 0) ids.Add(new CardInstanceId(value));
            else return [];
        return ids;
    }

    private static bool Eligible(MatchState state, PlayerId payer, CardInstanceId spell, CardInstanceId id, Kind kind) =>
        id != spell && (kind == Kind.Delve
            ? state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } exiled && exiled.Owner == payer
            : state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } tapped && tapped.Controller == payer
              && MagicRules.HasCurrentType(state, id, kind == Kind.Improvise ? MagicCardTypes.Artifact : MagicCardTypes.Creature));

    private static Kind KindOfSpell(MatchState state, CardInstanceId spell) =>
        state.Cards.TryGet(spell) is null ? Kind.None : KindOf(state.Cards.GetDefinition(spell));

    private static bool HasColor(MatchState state, CardInstanceId id, MagicColors color) =>
        MagicRules.HasCurrentColor(state, id, color.Letter().ToString());

    /// <summary>
    /// An error when a card the cast announced for convoke, improvise or delve can no longer pay as its payment question is
    /// answered - tapped for mana meanwhile, gone from the graveyard: the reduction it gave would otherwise be free.
    /// </summary>
    internal static string? StaleError(MatchState state, PlayerId payer, CardInstanceId spell, IReadOnlyList<string>? choices)
    {
        if (ChoiceOf(choices) is not { Count: > 0 } announced) return null;
        var kind = KindOfSpell(state, spell);
        return announced.All(id => Eligible(state, payer, spell, id, kind)) ? null
            : kind == Kind.Delve ? "Delve needs distinct cards from your graveyard."
            : "Convoke and improvise need distinct untapped permanents you control.";
    }

    /// <summary>The cost after the announced creatures pay their part; an error when the announcement can't pay.</summary>
    internal static string? Reduce(MatchState state, PlayerId payer, CardInstanceId spell, IReadOnlyList<CardInstanceId> creatures,
        MagicMana.ManaCost full, out MagicMana.ManaCost reduced)
    {
        reduced = full;
        var kind = KindOfSpell(state, spell);
        if (creatures.Count == 0 || creatures.Distinct().Count() != creatures.Count
            || creatures.Any(id => !Eligible(state, payer, spell, id, kind)))
            return kind == Kind.Delve ? "Delve needs distinct cards from your graveyard."
                : "Convoke and improvise need distinct untapped permanents you control.";
        var colors = full.Colors.ToList();
        var generic = full.Value;
        var unassigned = creatures.ToList();
        // Colored symbols first, each by a creature of that color (the fewest-colored creature first); the rest pay {1}.
        foreach (var color in kind == Kind.Convoke ? full.Colors : [])
        {
            var payer1 = unassigned.Where(id => HasColor(state, id, color))
                .OrderBy(id => AddAnyManaEffect.AllColours.Count(other => HasColor(state, id, other))).ThenBy(id => id.Value)
                .Cast<CardInstanceId?>().FirstOrDefault();
            if (payer1 is not { } chosen) continue;
            unassigned.Remove(chosen);
            colors.Remove(color);
        }
        if (unassigned.Count > generic) return "More creatures were announced for convoke than the cost has mana to pay.";
        reduced = new MagicMana.ManaCost(generic - unassigned.Count, colors, full.Snow);
        return null;
    }

    /// <summary>The fewest untapped creatures whose convoke makes the rest of the cost payable from the pool, or null.</summary>
    internal static IReadOnlyList<CardInstanceId>? Plan(MatchState state, PlayerId payer, CardInstanceId spell, MagicMana.ManaCost full)
    {
        var kind = KindOfSpell(state, spell);
        var pool = kind == Kind.Delve ? state.Zone(ZoneId.Of(ZoneKind.Graveyard, payer)).Order.ToArray()
            : state.Battlefields.Select(card => card.Id).ToArray();
        var candidates = pool.Where(id => Eligible(state, payer, spell, id, kind)).OrderBy(id => id.Value).ToList();
        if (candidates.Count == 0) return null;
        var chosen = new List<CardInstanceId>();
        // Prefer creatures that cover a colored symbol the pool lacks, then any creature.
        while (candidates.Count > 0)
        {
            if (Reduce(state, payer, spell, chosen, full, out var rest) is null && chosen.Count > 0 && MagicMana.CanPay(state, payer, rest) is null)
                return chosen;
            var remaining = chosen.Count == 0 ? full : rest;
            var next = kind != Kind.Convoke ? default
                : candidates.FirstOrDefault(id => remaining.Colors.Any(color => HasColor(state, id, color)));
            if (next == default)
            {
                if (remaining.Value == 0) return null;
                next = candidates[0];
            }
            candidates.Remove(next);
            chosen.Add(next);
            if (Reduce(state, payer, spell, chosen, full, out _) is not null) chosen.Remove(next);
        }
        return Reduce(state, payer, spell, chosen, full, out var last) is null && chosen.Count > 0 && MagicMana.CanPay(state, payer, last) is null
            ? chosen : null;
    }

    /// <summary>Taps (convoke, improvise) or exiles (delve) the cards the completed cast announced (CR 702.51a, 702.66a).</summary>
    internal static void Tap(MatchState state, CardInstanceId spell, IReadOnlyList<string>? choices, IEffectRuntime runtime)
    {
        if (ChoiceOf(choices) is not { Count: > 0 } creatures) return;
        if (KindOfSpell(state, spell) == Kind.Delve)
        {
            foreach (var id in creatures)
                if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card) runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, card.Owner));
            runtime.Log($"{creatures.Count} card(s) exiled for delve.");
            return;
        }
        foreach (var id in creatures)
            if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false }) runtime.Tap(id);
        runtime.Log($"{creatures.Count} permanent(s) tapped for convoke or improvise.");
    }
}

public sealed partial class MagicRules
{
    // A convoke cast of every convoke card in hand whose cost the fewest creatures make payable (CR 702.51).
    private IEnumerable<LegalAction> GetConvokeActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (!Convoke.Has(def) || IsLand(def) || RequiresX(def) || MagicCastingSacrificeCosts.Knows(def)) continue;
            var card = state.Cards.Get(id);
            if (SpellCostFor(state, card, def, player, null, out var full) is not null) continue;
            if (Convoke.Plan(state, player, id, full) is not { } creatures) continue;
            foreach (var program in CastPrograms(def))
            {
                string[] modes = [.. program.Modes, Convoke.Choice(creatures)];
                IEnumerable<PlayCardAction> plays = program.Targets.Count == 0
                    ? [new PlayCardAction { Player = player, Card = id, ChosenModes = modes }]
                    : EnumerateTargetCombinations(state, program.Targets, Teams, id).Select(combination => new PlayCardAction
                    {
                        Player = player, Card = id, ChosenModes = modes, Targets = combination.Cards, StackTargets = combination.Stack,
                        PlayerTargets = combination.Players,
                    });
                foreach (var play in plays)
                    if (Validate(state, play).Accepted)
                        yield return new LegalAction(play, program.Label.Length == 0
                            ? $"Play {def.Name} ({Convoke.KindOf(def).ToString().ToLowerInvariant()} {creatures.Count})"
                            : $"Play {def.Name}: {program.Label} ({Convoke.KindOf(def).ToString().ToLowerInvariant()} {creatures.Count})", def.Name);
            }
        }
    }
}
