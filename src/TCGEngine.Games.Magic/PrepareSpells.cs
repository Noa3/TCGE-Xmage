// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Prepare (CR 722, Secrets of Strixhaven): a permanent with a prepare spell becomes prepared
/// (entering prepared, or by an effect); its controller then creates a copy of the prepare spell
/// in exile and may cast that copy while the permanent remains prepared on the battlefield.
/// Casting the copy makes the permanent unprepared; if it leaves the battlefield the copy
/// ceases to exist. The prepare spell is printed as an inset segment at the end of the card's
/// text: its name, a "Sorcery {cost}" / "Instant {cost}" line, then the spell's text.
/// </summary>
internal static partial class PrepareSpells
{
    internal const string PreparedTag = "magic.prepared";
    internal const string CopyTagPrefix = "magic.prepare-copy:";

    [GeneratedRegex(@"\A(?<type>Instant|Sorcery) (?<cost>(?:\{[0-9WUBRGXS]+\})+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex TypeCostLine();

    [GeneratedRegex(@"\A(?<who>.+?) enters prepared\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex EntersPreparedLine();

    internal sealed record Segment(string Name, string Type, string CostSymbols, string OracleText, int StartField, IReadOnlyList<string> Lines);

    internal static bool IsEntersPreparedLine(string line, string cardName)
    {
        var match = EntersPreparedLine().Match(line.Trim());
        return match.Success && (match.Groups["who"].Value is var who
            && (who == cardName || who == "This creature" || who == "This permanent"
                || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')]));
    }

    /// <summary>The prepare segment of a card's oracle text, or null when it prints none.</summary>
    internal static Segment? Read(string oracleText)
    {
        if (!oracleText.Contains("prepared", StringComparison.OrdinalIgnoreCase)) return null;
        var fields = oracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0).ToArray();
        for (var i = 1; i < fields.Length; i++)
        {
            var match = TypeCostLine().Match(fields[i]);
            if (!match.Success) continue;
            var name = fields[i - 1];
            if (name.EndsWith('.') || name.Contains(':') || name.Contains('{') || name.Length > 40) continue;
            if (i + 1 >= fields.Length) continue;
            return new Segment(name, match.Groups["type"].Value, match.Groups["cost"].Value,
                string.Join("$", fields[(i + 1)..]), i - 1, fields[(i - 1)..]);
        }
        return null;
    }

    internal static Segment? Read(XmageCard card) => Read(card.OracleText);

    internal static Segment? Read(CardDefinition definition) => Read(definition.OracleText);

    private const string IdSuffix = "#prepare";

    /// <summary>
    /// Whether this definition is a prepare spell: a copy that exists only while its permanent is prepared, never a card a
    /// deck can hold. Several are named like a card of their own (Grave Researcher's Reanimate), so names must not find them.
    /// </summary>
    internal static bool IsInset(CardDefinition definition) => definition.Id.EndsWith(IdSuffix, StringComparison.Ordinal);

    /// <summary>The synthetic definition of a card's prepare spell, id "&lt;card id&gt;#prepare".</summary>
    internal static CardDefinition ToDefinition(CardDefinition original, Segment segment)
    {
        var generic = 0;
        var colors = new List<string>();
        foreach (Match symbol in Regex.Matches(segment.CostSymbols, @"\{([0-9WUBRGXS]+)\}"))
        {
            var text = symbol.Groups[1].Value;
            if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
            else if (text is "X" or "S") { /* X is read by the spell itself; S is snow, carried in the cost text */ }
            else colors.Add(text switch { "W" => "White", "U" => "Blue", "B" => "Black", "R" => "Red", _ => "Green" });
        }
        return new CardDefinition
        {
            Id = original.Id + IdSuffix,
            Name = segment.Name,
            OracleText = segment.OracleText,
            RulesText = segment.OracleText,
            Types = [segment.Type],
            Keywords = [],
            Tags = [],
            Stats = CardStats.Empty,
            Costs = [],
            // CardDefinition.ManaValue carries the generic part only (MagicCardPool.GetManaCost adds the colors).
            ManaValue = generic,
            ManaColors = colors,
            PrintedManaCost = segment.CostSymbols,
            SetCode = original.SetCode,
            CollectorNumber = original.CollectorNumber,
            Rarity = original.Rarity,
            RulesVersion = original.RulesVersion,
            LocalizedNames = original.LocalizedNames,
            // The spell readers only complete printed programs: the copy carries the original printing's
            // provenance, marked as a rewritten program (StrippedClosingKey) since its name is the inset's.
            Extra = new Dictionary<string, System.Text.Json.JsonElement>(original.Extra)
            {
                [SpellInterpreter.StrippedClosingKey] = System.Text.Json.JsonSerializer.SerializeToElement(true),
            },
        };
    }

    /// <summary>Whether it is (still) prepared: the prepared tag on the permanent itself.</summary>
    internal static bool IsPrepared(CardInstance card) => card.Tags.Contains(PreparedTag);

    /// <summary>The permanent a prepare copy in exile belongs to, from its tag.</summary>
    internal static CardInstanceId? SourceOf(CardInstance copy)
    {
        foreach (var tag in copy.Tags)
            if (tag.StartsWith(CopyTagPrefix, StringComparison.Ordinal)
                && long.TryParse(tag.AsSpan(CopyTagPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                return new CardInstanceId(value);
        return null;
    }

    /// <summary>Whether the definition prints that the permanent enters prepared.</summary>
    internal static bool EntersPrepared(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(field => field.Trim()).Any(field => IsEntersPreparedLine(field, definition.Name));

    /// <summary>Makes a permanent prepared (when it has a prepare spell and is not already): marks it and puts the copy in exile.</summary>
    internal static void BecomePrepared(MatchState state, IEffectRuntime runtime, CardInstance permanent, MagicCardPool pool) =>
        BecomePrepared(state, runtime, permanent);

    /// <summary>Makes a permanent prepared from its own printed prepare segment (no pool lookup needed).</summary>
    internal static void BecomePrepared(MatchState state, IEffectRuntime runtime, CardInstance permanent)
    {
        if (permanent.Zone.Kind != ZoneKind.Battlefield || permanent.IsFaceDown || IsPrepared(permanent)) return;
        var definition = state.Cards.GetDefinition(permanent.Id);
        if (Read(definition) is not { } segment) return;
        var prepareDefinition = ToDefinition(definition, segment);
        permanent.Tags.Add(PreparedTag);
        var copy = new CardInstance(new CardInstanceId(state.NextCardInstanceId()), prepareDefinition.Id,
            ZoneId.Of(ZoneKind.Exile, permanent.Controller), permanent.Controller, permanent.Controller);
        state.Cards.Add(copy);
        state.Zone(ZoneId.Of(ZoneKind.Exile, permanent.Controller)).InsertAtTop(copy.Id);
        copy.Tags.Add(CopyTagPrefix + permanent.Id.Value.ToString(CultureInfo.InvariantCulture));
        runtime.Log($"{state.Cards.GetDefinition(permanent.Id).Name} becomes prepared.");
    }

    /// <summary>Ends the prepared state: the mark goes, and any copy left in exile ceases with it.</summary>
    internal static void Unprepare(MatchState state, CardInstance permanent)
    {
        permanent.Tags.Remove(PreparedTag);
        foreach (var zone in state.Zones)
            foreach (var id in zone.Order.ToArray())
                if (state.Cards.TryGet(id) is { } copy && SourceOf(copy) == permanent.Id)
                    copy.Tags.RemoveWhere(tag => tag.StartsWith(CopyTagPrefix, StringComparison.Ordinal));
    }

    /// <summary>Whether this exile card is a prepare copy its caster may cast right now.</summary>
    internal static bool CanCast(MatchState state, CardInstance copy, PlayerId player)
    {
        if (copy.Zone.Kind != ZoneKind.Exile || SourceOf(copy) is not { } source) return false;
        return state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } permanent
            && IsPrepared(permanent) && permanent.Controller == player;
    }
}

public sealed partial class MagicRules
{
    /// <summary>Prepare copies in exile their controller may cast (CR 722.2a).</summary>
    private IEnumerable<LegalAction> GetPreparedActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Exile, player)).Order.ToArray())
        {
            if (state.Cards.TryGet(id) is not { } copy || !PrepareSpells.CanCast(state, copy, player)) continue;
            var def = state.Cards.GetDefinition(id);
            if (!_pool.HasSpell(def.Id)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
            {
                var cast = new PlayCardAction
                {
                    Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack, PlayerTargets = target.Players,
                };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Cast {def.Name}", def.Name);
            }
        }
    }
}
