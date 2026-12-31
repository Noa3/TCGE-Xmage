// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ can't attack unless &lt;condition&gt;." statics checked when attackers are declared (CR 508.1c):
/// board, graveyard, spell-history, land and creature-control conditions.
/// </summary>
internal static partial class AttackConditionStatics
{
    internal sealed record Gate(Func<MatchState, CardInstance, PlayerId, bool> Allows, string Printed);

    [GeneratedRegex(@"\A(?<who>.+) can't attack unless (?<cond>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\Ayou control (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more (?<what>artifacts|creatures|lands|enchantments)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlAtLeast();

    [GeneratedRegex(@"\Ayou control (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more other (?<what>[A-Z][A-Za-z]+s?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex OtherSubtypeAtLeast();

    [GeneratedRegex(@"\Athere (?:is|are) (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more (?<what>[A-Z][A-Za-z]+s?) on the battlefield\z", RegexOptions.CultureInvariant)]
    private static partial Regex BattlefieldSubtypeAtLeast();

    [GeneratedRegex(@"\Athere is an? (?<what>Plains|Island|Swamp|Mountain|Forest) on the battlefield\z", RegexOptions.CultureInvariant)]
    private static partial Regex BattlefieldBasicLand();

    [GeneratedRegex(@"\Athere (?:is|are) (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more cards in your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex OwnGraveyardAtLeast();

    [GeneratedRegex(@"\Adefending player has (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more cards in their graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex DefenderGraveyardAtLeast();

    [GeneratedRegex(@"\Ayou control a (?<p>\d+)/(?<t>\d+) creature\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlStatsCreature();

    [GeneratedRegex(@"\Ayou control (?<another>another )?creature with power (?<n>\d+) or greater\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlPowerCreature();

    [GeneratedRegex(@"\Ayou control a creature with flying\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlFlyingCreature();

    [GeneratedRegex(@"\Ayou control another artifact\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlAnotherArtifact();

    [GeneratedRegex(@"\Ayou control an artifact\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlArtifact();

    [GeneratedRegex(@"\Ayou control a Knight or a Soldier\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlKnightOrSoldier();

    [GeneratedRegex(@"\Adefending player controls a blue permanent\z", RegexOptions.CultureInvariant)]
    private static partial Regex DefenderBluePermanent();

    [GeneratedRegex(@"\Adefending player controls a creature with flying\z", RegexOptions.CultureInvariant)]
    private static partial Regex DefenderFlyingCreature();

    [GeneratedRegex(@"\Adefending player controls a snow land\z", RegexOptions.CultureInvariant)]
    private static partial Regex DefenderSnowLand();

    [GeneratedRegex(@"\Adefending player is poisoned\z", RegexOptions.CultureInvariant)]
    private static partial Regex DefenderPoisoned();

    private static readonly ConcurrentDictionary<string, Gate?> Cache = new(StringComparer.Ordinal);

    internal static bool IsLine(string name, string line) => Read(name, line) is not null;

    internal static Gate? Of(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature)
            ? definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).FirstOrDefault(gate => gate is not null)
            : null;

    private static Gate? Read(string name, string line)
    {
        var text = line.Trim();
        // Wayward Swordtooth: both halves read the same condition (BlockConditionStatics reads the block half).
        if (CityBlessingRestriction.Is(text)) text = CityBlessingRestriction.Half(text, "attack");
        if (!text.Contains("can't attack unless", StringComparison.Ordinal)) return null;
        return Cache.GetOrAdd(name + "|" + text, _ => Parse(name, text));
    }

    private static Gate? Parse(string name, string text)
    {
        if (Sentence().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who != "this creature" && who != "This creature"
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        var cond = match.Groups["cond"].Value;
        Func<MatchState, CardInstance, PlayerId, bool>? allows = cond switch
        {
            "you control more creatures than defending player" => (state, card, defender) =>
                CountControlled(state, card.Controller, MagicCardTypes.Creature) > CountControlled(state, defender, MagicCardTypes.Creature),
            "you control more lands than defending player" => (state, card, defender) =>
                MagicRules.CountCurrentLands(state, card.Controller, null) > MagicRules.CountCurrentLands(state, defender, null),
            "you've cast a creature spell this turn" => (state, card, _) =>
                CreatureSpellsCastThisTurn(state, card.Controller) > 0,
            "you've cast a noncreature spell this turn" => (state, card, _) =>
                SpellCastCounts.OfPlayer(state, card.Controller, noncreature: true, state.TurnNumber) > 0,
            "you have the city's blessing" => (state, card, _) => CityBlessing.Has(state, card.Controller),
            _ => ReadStructured(cond),
        };
        return allows is null ? null : new Gate(allows, text);
    }

    private static Func<MatchState, CardInstance, PlayerId, bool>? ReadStructured(string cond)
    {
        if (ControlAtLeast().Match(cond) is { Success: true } atLeast && CountWord(atLeast.Groups["n"].Value) is { } required)
        {
            var what = atLeast.Groups["what"].Value;
            var type = what switch
            {
                "artifacts" => MagicCardTypes.Artifact, "creatures" => MagicCardTypes.Creature,
                "lands" => MagicCardTypes.Land, _ => MagicCardTypes.Enchantment,
            };
            return (state, card, _) => CountControlled(state, card.Controller, type) >= required;
        }
        if (OtherSubtypeAtLeast().Match(cond) is { Success: true } subtype && CountWord(subtype.Groups["n"].Value) is { } subtypeCount)
        {
            var singular = Singular(subtype.Groups["what"].Value);
            return (state, card, _) => CountSubtype(state, card.Controller, singular, except: card.Id) >= subtypeCount;
        }
        if (BattlefieldSubtypeAtLeast().Match(cond) is { Success: true } field && CountWord(field.Groups["n"].Value) is { } fieldCount)
        {
            var singular = Singular(field.Groups["what"].Value);
            return (state, _, _) => state.Battlefields.Count(permanent => !permanent.IsFaceDown
                && MagicRules.HasCurrentSubtype(state, permanent.Id, singular)) >= fieldCount;
        }
        if (BattlefieldBasicLand().Match(cond) is { Success: true } basic)
            return (state, _, _) => state.Battlefields.Any(permanent => !permanent.IsFaceDown
                && MagicRules.HasCurrentSubtype(state, permanent.Id, basic.Groups["what"].Value));
        if (OwnGraveyardAtLeast().Match(cond) is { Success: true } own && CountWord(own.Groups["n"].Value) is { } ownCount)
            return (state, card, _) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, card.Controller)).Order.Count >= ownCount;
        if (DefenderGraveyardAtLeast().Match(cond) is { Success: true } theirs && CountWord(theirs.Groups["n"].Value) is { } theirCount)
            return (state, _, defender) => defender.IsValid && state.Players.Any(player => player.Id == defender)
                && state.Zone(ZoneId.Of(ZoneKind.Graveyard, defender)).Order.Count >= theirCount;
        if (ControlStatsCreature().Match(cond) is { Success: true } stats
            && int.TryParse(stats.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var power)
            && int.TryParse(stats.Groups["t"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var toughness))
            return (state, card, _) => state.Battlefields.Any(permanent => permanent.Controller == card.Controller
                && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature)
                && MagicRules.PowerOf(state, permanent) == power && MagicRules.ToughnessOf(state, permanent) == toughness);
        if (ControlPowerCreature().Match(cond) is { Success: true } stronger
            && int.TryParse(stronger.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minimum))
        {
            var another = stronger.Groups["another"].Success;
            return (state, card, _) => state.Battlefields.Any(permanent => permanent.Controller == card.Controller
                && (!another || permanent.Id != card.Id) && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature)
                && MagicRules.PowerOf(state, permanent) >= minimum);
        }
        if (ControlFlyingCreature().IsMatch(cond))
            return (state, card, _) => state.Battlefields.Any(permanent => permanent.Controller == card.Controller
                && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature)
                && MagicRules.HasBlockingKeyword(state, permanent, MagicKeywords.Flying));
        if (ControlAnotherArtifact().IsMatch(cond))
            return (state, card, _) => state.Battlefields.Any(permanent => permanent.Controller == card.Controller
                && permanent.Id != card.Id && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Artifact));
        if (ControlArtifact().IsMatch(cond))
            return (state, card, _) => state.Battlefields.Any(permanent => permanent.Controller == card.Controller
                && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Artifact));
        if (ControlKnightOrSoldier().IsMatch(cond))
            return (state, card, _) => CountSubtype(state, card.Controller, "Knight") + CountSubtype(state, card.Controller, "Soldier") > 0;
        if (DefenderBluePermanent().IsMatch(cond))
            return (state, _, defender) => defender.IsValid && state.Battlefields.Any(permanent => permanent.Controller == defender
                && MagicRules.ProtectionSourceColors(state, permanent.Id).Contains("blue", StringComparer.Ordinal));
        if (DefenderFlyingCreature().IsMatch(cond))
            return (state, _, defender) => defender.IsValid && state.Battlefields.Any(permanent => permanent.Controller == defender
                && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature)
                && MagicRules.HasBlockingKeyword(state, permanent, MagicKeywords.Flying));
        if (DefenderSnowLand().IsMatch(cond))
            return (state, _, defender) => defender.IsValid && state.Battlefields.Any(permanent => permanent.Controller == defender
                && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Land)
                && MagicRules.HasCurrentSupertype(state, permanent.Id, "Snow"));
        if (DefenderPoisoned().IsMatch(cond))
            return (state, _, defender) => defender.IsValid && state.Players.Any(player => player.Id == defender
                && player.Resources[MagicCounters.Poison] > 0);
        return null;
    }

    private static int CountControlled(MatchState state, PlayerId player, string type) =>
        state.Battlefields.Count(permanent => permanent.Controller == player && !permanent.IsFaceDown
            && MagicRules.HasCurrentType(state, permanent.Id, type));

    private static int CountSubtype(MatchState state, PlayerId player, string subtype, CardInstanceId except = default) =>
        state.Battlefields.Count(permanent => permanent.Controller == player && !permanent.IsFaceDown
            && permanent.Id != except && MagicRules.HasCurrentSubtype(state, permanent.Id, subtype));

    private static int CreatureSpellsCastThisTurn(MatchState state, PlayerId player) =>
        Math.Max(0, SpellCastCounts.OfPlayer(state, player, noncreature: false, state.TurnNumber)
            - SpellCastCounts.OfPlayer(state, player, noncreature: true, state.TurnNumber));

    private static int? CountWord(string word) => word switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7,
        "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
    };

    private static string Singular(string plural) =>
        plural.EndsWith("ves", StringComparison.OrdinalIgnoreCase) ? plural[..^3] + "f"
        : plural.EndsWith("ies", StringComparison.OrdinalIgnoreCase) ? plural[..^3] + "y"
        : plural.EndsWith("es", StringComparison.OrdinalIgnoreCase) && plural.EndsWith("sses", StringComparison.OrdinalIgnoreCase) is false
            && plural.EndsWith("shes", StringComparison.OrdinalIgnoreCase) is false ? plural[..^2]
        : plural.EndsWith("s", StringComparison.OrdinalIgnoreCase) ? plural[..^1] : plural;
}
