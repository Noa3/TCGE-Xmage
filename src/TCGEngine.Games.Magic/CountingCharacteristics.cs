// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~'s power and toughness are each equal to the number of &lt;things&gt;." - a characteristic-defining ability that counts
/// (CR 604.3, layer 7a). It works in every zone (CR 208.2a): on the stack and the battlefield it counts for the controller,
/// elsewhere for the owner.
/// </summary>
internal static partial class CountingCharacteristics
{
    [GeneratedRegex(@"\A(?<who>.+?)'s power and toughness are each equal to (?:(?<plus>\d+) plus |(?<twice>twice) )?the number of (?<what>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\A(?<who>.+?)'s (?<side>power|toughness) is equal to (?:(?<plus>\d+) plus )?the number of (?<what>[^.]+?)(?: and its toughness is equal to that number plus (?<more>\d+))?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex OneSide();

    [GeneratedRegex(@"\A(?<who>.+?)'s power and toughness are each equal to your life total\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LifeTotal();

    private static readonly string[] BasicLandTypes = ["Plains", "Island", "Swamp", "Mountain", "Forest"];

    /// <summary>What is counted, relative to the counting player.</summary>
    internal sealed record Program(string Text, Func<MatchState, PlayerId, int> Count)
    {
        // A count of the object itself ("the number of cards exiled with it", CR 607.2a), read instead of Count.
        internal Func<MatchState, CardInstance, int>? CountOfObject { get; init; }
        // Which printed sides are "*" and how each is derived from the count (CR 604.3, 208.2).
        internal bool SetsPower { get; init; } = true;
        internal bool SetsToughness { get; init; } = true;
        internal int Factor { get; init; } = 1;
        internal int PowerPlus { get; init; }
        internal int ToughnessPlus { get; init; }
    }

    private static bool IsSelf(string who, string name) =>
        who == name || who == "This creature" || name.Contains(',') && who == name[..name.IndexOf(',')];

    internal static Program? Read(string name, string line)
    {
        var text = StripReminder(line.Trim());
        if (Sentence().Match(text) is { Success: true } match)
        {
            if (IsSelf(match.Groups["who"].Value, name) && !match.Groups["plus"].Success && !match.Groups["twice"].Success
                && ExiledWithIt.IsCount(match.Groups["what"].Value))
                return new Program(line.Trim(), static (_, _) => 0) { CountOfObject = ExiledWithIt.Count };
            if (!IsSelf(match.Groups["who"].Value, name) || Counter(match.Groups["what"].Value) is not { } count) return null;
            var plus = match.Groups["plus"].Success ? int.Parse(match.Groups["plus"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            return new Program(line.Trim(), count) { Factor = match.Groups["twice"].Success ? 2 : 1, PowerPlus = plus, ToughnessPlus = plus };
        }
        if (OneSide().Match(text) is { Success: true } side)
        {
            if (!IsSelf(side.Groups["who"].Value, name) || Counter(side.Groups["what"].Value) is not { } count) return null;
            var plus = side.Groups["plus"].Success ? int.Parse(side.Groups["plus"].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            var power = side.Groups["side"].Value == "power";
            if (side.Groups["more"].Success)
                return power ? new Program(line.Trim(), count)
                {
                    PowerPlus = plus, ToughnessPlus = plus + int.Parse(side.Groups["more"].Value, System.Globalization.CultureInfo.InvariantCulture),
                } : null;
            return new Program(line.Trim(), count) { SetsPower = power, SetsToughness = !power, PowerPlus = plus, ToughnessPlus = plus };
        }
        if (LifeTotal().Match(text) is { Success: true } life && IsSelf(life.Groups["who"].Value, name))
            return new Program(line.Trim(), (state, player) => state.TryGetPlayer(player, out var owner) ? Math.Max(0, owner.Life) : 0);
        return null;
    }

    private static string StripReminder(string text) =>
        text.EndsWith(')') && text.LastIndexOf(" (", StringComparison.Ordinal) is var at && at > 0 ? text[..at] : text;

    private static Func<MatchState, PlayerId, int>? Counter(string what)
    {
        // "X plus the number of Y" (Soulless One / Abomination of Llanowar / Dauntless Dourbark).
        const string mid = " plus the number of ";
        if (what.IndexOf(mid, StringComparison.Ordinal) is var at && at > 0
            && Counter(what[..at]) is { } left && Counter(what[(at + mid.Length)..]) is { } right)
            return (state, player) => left(state, player) + right(state, player);
        return what switch
        {
        "lands you control" => (state, player) => Controlled(state, player, card => MagicRules.HasCurrentType(state, card, MagicCardTypes.Land)),
        "creatures you control" => (state, player) => Controlled(state, player, card => MagicRules.HasCurrentType(state, card, MagicCardTypes.Creature)),
        "artifacts you control" => (state, player) => Controlled(state, player, card => MagicRules.HasCurrentType(state, card, MagicCardTypes.Artifact)),
        "enchantments you control" => (state, player) => Controlled(state, player, card => MagicRules.HasCurrentType(state, card, MagicCardTypes.Enchantment)),
        "cards in your hand" => (state, player) => state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Count,
        "cards in your graveyard" => (state, player) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.Count,
        "creature cards in your graveyard" => (state, player) => CreatureCards(state, [player]),
        "creature cards in all graveyards" => (state, _) => CreatureCards(state, state.Players.Select(p => p.Id)),
        "cards in all graveyards" => (state, _) => state.Players.Sum(p => state.Zone(ZoneId.Of(ZoneKind.Graveyard, p.Id)).Order.Count),
        "cards in your opponents' graveyards" => (state, player) => state.Players.Where(p => p.Id != player)
            .Sum(p => state.Zone(ZoneId.Of(ZoneKind.Graveyard, p.Id)).Order.Count),
        "creatures on the battlefield" => (state, _) => state.Battlefields.Count(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)),
        "instant cards in all graveyards" => (state, _) => TypedCards(state, MagicCardTypes.Instant),
        "sorcery cards in all graveyards" => (state, _) => TypedCards(state, MagicCardTypes.Sorcery),
        "artifact cards in all graveyards" => (state, _) => TypedCards(state, MagicCardTypes.Artifact),
        "enchantment cards in all graveyards" => (state, _) => TypedCards(state, MagicCardTypes.Enchantment),
        "land cards in all graveyards" => (state, _) => TypedCards(state, MagicCardTypes.Land),
        "card types among cards in all graveyards" => (state, _) => GraveyardCardTypes(state, state.Players.Select(p => p.Id)),
        "card types among cards in your graveyard" => (state, player) => GraveyardCardTypes(state, [player]),
        "instant and sorcery cards in your graveyard" => (state, player) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.Count(id =>
            state.Cards.GetDefinition(id) is var card && (card.HasType(MagicCardTypes.Instant) || card.HasType(MagicCardTypes.Sorcery))),
        "cards in your opponents' hands" => (state, player) => state.Players.Where(p => p.Id != player)
            .Sum(p => state.Zone(ZoneId.Of(ZoneKind.Hand, p.Id)).Order.Count),
        // "cards you've drawn this turn" (Duelist of the Mind): the resource mirror of the
        // second-draw count, read for the counting player.
        "cards you've drawn this turn" => (state, player) => state.Player(player).Resources[InterveningIfGate.CardsDrawnTurnKey],
        _ => LandTypeCounter(what) ?? CreatureTypeCounter(what) ?? PermanentCounter(what) ?? GenericCounter(what),
        };
    }

    // "<Subtype> cards in your graveyard / all graveyards" (Soulless One, Abomination of Llanowar).
    private static Func<MatchState, PlayerId, int>? GenericCounter(string what)
    {
        const string yourG = " cards in your graveyard";
        const string allG = " cards in all graveyards";
        if (what.EndsWith(yourG, StringComparison.Ordinal))
        {
            var raw = what[..^yourG.Length];
            if (raw.Contains(' ') || IsCardTypeWord(raw)) return null;
            var subtype = Singular(raw);
            return (state, player) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.Count(id =>
                MagicRules.HasCurrentSubtype(state, id, subtype));
        }
        if (what.EndsWith(allG, StringComparison.Ordinal))
        {
            var raw = what[..^allG.Length];
            if (raw.Contains(' ') || IsCardTypeWord(raw)) return null;
            var subtype = Singular(raw);
            return (state, _) => state.Players.Sum(p => state.Zone(ZoneId.Of(ZoneKind.Graveyard, p.Id)).Order.Count(id =>
                MagicRules.HasCurrentSubtype(state, id, subtype)));
        }
        return null;
    }

    private static bool IsCardTypeWord(string word) => word.ToLowerInvariant() is
        "land" or "creature" or "artifact" or "enchantment" or "instant" or "sorcery" or "planeswalker" or "battle" or "kindred" or "tribal";

    private static string Singular(string word) => word switch
    {
        "Elves" => "Elf",
        "Zombies" => "Zombie",
        _ => word.EndsWith('s') ? word[..^1] : word,
    };

    private static int GraveyardCardTypes(MatchState state, IEnumerable<PlayerId> owners) => owners
        .SelectMany(owner => state.Zone(ZoneId.Of(ZoneKind.Graveyard, owner)).Order)
        .SelectMany(id => state.Cards.GetDefinition(id).Types).Where(type => CardTypeNames.Contains(type)).Distinct().Count();

    private static readonly HashSet<string> CardTypeNames = new(StringComparer.Ordinal)
    {
        MagicCardTypes.Artifact, MagicCardTypes.Creature, MagicCardTypes.Enchantment, MagicCardTypes.Instant, MagicCardTypes.Land,
        MagicCardTypes.Sorcery, "Planeswalker", "Battle", "Kindred", "Tribal",
    };

    // "<permanents> you control / on the battlefield / your opponents control": "artifact creatures", "nonland permanents",
    // "permanents", "tapped creatures", "untapped lands", a basic land type or a creature type (CR 109, 205).
    private static Func<MatchState, PlayerId, int>? PermanentCounter(string what)
    {
        foreach (var (suffix, scope) in new[] { (" you control", 0), (" on the battlefield", 1), (" your opponents control", 2) })
        {
            if (!what.EndsWith(suffix, StringComparison.Ordinal)) continue;
            if (Kind(what[..^suffix.Length]) is not { } kind) return null;
            return (state, player) => state.Battlefields.Count(card => scope switch
            {
                0 => card.Controller == player, 2 => card.Controller != player, _ => true,
            } && kind(state, card));
        }
        return null;
    }

    private static Func<MatchState, CardInstance, bool>? Kind(string plural)
    {
        var words = plural.Split(' ');
        if (words.Length is 0 or > 2) return null;
        var noun = words[^1] switch
        {
            "permanents" => (Func<MatchState, CardInstance, bool>)((_, _) => true),
            "creatures" => (state, card) => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
            "artifacts" => (state, card) => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
            "enchantments" => (state, card) => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment),
            "lands" => (state, card) => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
            "planeswalkers" => (state, card) => MagicRules.HasCurrentType(state, card.Id, "Planeswalker"),
            _ => null,
        };
        if (noun is null) return null;
        if (words.Length == 1) return noun;
        Func<MatchState, CardInstance, bool>? adjective = words[0] switch
        {
            "artifact" => (state, card) => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
            "enchantment" => (state, card) => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment),
            "land" => (state, card) => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
            "creature" => (state, card) => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
            "nonland" => (state, card) => !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
            "noncreature" => (state, card) => !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
            "nontoken" => (_, card) => !card.IsToken,
            "tapped" => (_, card) => card.IsTapped,
            "untapped" => (_, card) => !card.IsTapped,
            "basic" => (state, card) => MagicRules.HasCurrentType(state, card.Id, "Basic"),
            "legendary" => (state, card) => MagicRules.HasCurrentType(state, card.Id, "Legendary"),
            _ => null,
        };
        return adjective is null ? null : (state, card) => noun(state, card) && adjective(state, card);
    }

    // "Goblins on the battlefield", "Elves you control": a creature type, counted on the current permanents (CR 205.3m).
    private static Func<MatchState, PlayerId, int>? CreatureTypeCounter(string what)
    {
        foreach (var (suffix, everyone) in new[] { (" on the battlefield", true), (" you control", false) })
        {
            if (!what.EndsWith(suffix, StringComparison.Ordinal)) continue;
            var plural = what[..^suffix.Length];
            var type = CreatureTypes.All.FirstOrDefault(t => Plural(t) == plural);
            if (type is null) return null;
            return everyone
                ? (state, _) => state.Battlefields.Count(card => MagicRules.HasCurrentSubtype(state, card.Id, type))
                : (state, player) => Controlled(state, player, card => MagicRules.HasCurrentSubtype(state, card, type));
        }
        return null;
    }

    private static string Plural(string type) => type switch
    {
        "Elf" => "Elves", "Dwarf" => "Dwarves", "Wolf" => "Wolves", "Werewolf" => "Werewolves",
        _ when type.EndsWith('s') || type.EndsWith("ch", StringComparison.Ordinal) || type.EndsWith('x') => type + "es",
        _ => type + "s",
    };

    private static int TypedCards(MatchState state, string type) => state.Players.Sum(p =>
        state.Zone(ZoneId.Of(ZoneKind.Graveyard, p.Id)).Order.Count(id =>
            state.Cards.GetDefinition(id).Types.Contains(type, StringComparer.Ordinal)));

    // "Forests you control", "Plains you control": the basic land type, counted on the current permanents.
    private static Func<MatchState, PlayerId, int>? LandTypeCounter(string what)
    {
        const string suffix = " you control";
        if (!what.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var plural = what[..^suffix.Length];
        var type = BasicLandTypes.FirstOrDefault(t => plural == t || plural == t + "s" || plural == t + "es");
        return type is null ? null : (state, player) => Controlled(state, player, card => MagicRules.HasCurrentSubtype(state, card, type));
    }

    private static int Controlled(MatchState state, PlayerId player, Func<CardInstanceId, bool> counts) =>
        state.Battlefields.Count(card => card.Controller == player && counts(card.Id));

    private static int CreatureCards(MatchState state, IEnumerable<PlayerId> owners) => owners.Sum(owner =>
        state.Zone(ZoneId.Of(ZoneKind.Graveyard, owner)).Order.Count(id =>
            state.Cards.GetDefinition(id).Types.Contains(MagicCardTypes.Creature, StringComparer.Ordinal)));

    // Older catalogue rows print "*"; newer ones carry the CDA card's printed */* as 0/0.
    private static bool Star(CardDefinition card, string key) => card.Extra.TryGetValue(key, out var value)
        && value.ValueKind == JsonValueKind.String && value.GetString() is "*" or "0";

    /// <summary>The program of a card whose "*" sides are exactly the sides one counting sentence defines.</summary>
    internal static Program? Of(CardDefinition definition)
    {
        var programs = definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).OfType<Program>().ToArray();
        if (programs is not [var program]) return null;
        var power = definition.Extra.TryGetValue("printedPower", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        var toughness = definition.Extra.TryGetValue("printedToughness", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        return Matches(power, toughness, program) ? program : null;
    }

    // Older catalogue rows print "*"; newer ones carry a counted side as 0. "*+1" is the printed form of "that number plus 1".
    private static bool Matches(string? power, string? toughness, Program program)
    {
        static bool Counted(string? side, int plus) => side is "*" or "0" && plus == 0 || side == $"*+{plus}" || side == $"{plus}+*"
            || side == plus.ToString(System.Globalization.CultureInfo.InvariantCulture) && plus > 0 || side == "*" && plus > 0;
        static bool Fixed(string? side) => int.TryParse(side, out _);
        return (program.SetsPower ? Counted(power, program.PowerPlus) : Fixed(power))
            && (program.SetsToughness ? Counted(toughness, program.ToughnessPlus) : Fixed(toughness));
    }

    internal static bool IsSentence(XmageCard card, string line) => Read(card.Name, line) is { } program && Matches(card.Power, card.Toughness, program);

    internal static (int Power, int Toughness)? CurrentBase(MatchState state, CardInstance card, CardDefinition definition)
    {
        if (card.IsFaceDown || Of(definition) is not { } program) return null;
        // CR 109.5 / 208.2a: the controller of a spell or permanent, otherwise the owner.
        var player = card.Zone.Kind is ZoneKind.Stack or ZoneKind.Battlefield && card.Controller.IsValid ? card.Controller : card.Owner;
        var count = (program.CountOfObject?.Invoke(state, card) ?? program.Count(state, player)) * program.Factor;
        return (program.SetsPower ? count + program.PowerPlus : definition.Stats.Power,
            program.SetsToughness ? count + program.ToughnessPlus : definition.Stats.Toughness);
    }
}
