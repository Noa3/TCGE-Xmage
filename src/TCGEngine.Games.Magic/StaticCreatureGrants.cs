// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Static abilities of a permanent that change a group of creatures (CR 604.1, 613): "Other Elf creatures you control get
/// +1/+1.", "All Sliver creatures have flying.", "Creatures you control get +1/+0 and have haste."
/// </summary>
/// <remarks>
/// Read from the board whenever stats or keywords are asked, so nothing is stamped on the creatures and the effect ends the
/// moment its source leaves or is turned face down. A later "loses &lt;keyword&gt; until end of turn" still wins (CR 613.7).
/// </remarks>
internal static partial class StaticCreatureGrants
{
    [GeneratedRegex(@"\A(?<all>All |Other |Each (?:other )?)?(?<subject>Mounts (?:and|or) Vehicles|Creatures named [A-Z][A-Za-z'’\-]*(?: [A-Z][A-Za-z'’\-]*)*|[A-Za-z-]+(?: [A-Za-z-]+)?(?: (?:and|or) [A-Za-z-]+)*)(?<scope> you control| your opponents control)?(?<chosen> of the chosen type)?(?<chosenColor> of the chosen color)?(?<that> that's [A-Za-z,'’ ,]+?| that are [a-z ]+?)?(?: with (?<with>[a-z ]+?|\+1/\+1 counters on (?:it|them)|a \+1/\+1 counter on (?:it|them)))? (?:get|gets) (?:an additional )?(?<p>[+-]\d+)/(?<t>[+-]\d+)(?: for each (?<each>.+))?(?: and (?:(?:have|has) (?<kw>[a-z0-9{}, ]+)|are (?<kw>indestructible)))?\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Boost();

    [GeneratedRegex(@"\A(?<all>All |Other |Each (?:other )?)?(?<subject>Mounts (?:and|or) Vehicles|Creatures named [A-Z][A-Za-z'’\-]*(?: [A-Z][A-Za-z'’\-]*)*|[A-Za-z-]+(?: [A-Za-z-]+)?(?: (?:and|or) [A-Za-z-]+)*)(?<scope> you control| your opponents control)?(?<chosen> of the chosen type)?(?<chosenColor> of the chosen color)?(?<that> that's [A-Za-z,'’ ,]+?| that are [a-z ]+?)?(?: with (?<with>[a-z ]+?|\+1/\+1 counters on (?:it|them)|a \+1/\+1 counter on (?:it|them)))? (?:have|has) (?<kw>[a-z0-9{}, ]+)\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Grant();

    [GeneratedRegex(@"\s*(?:<i>)?\([^()]*\)(?:</i>)?\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingReminder();

    internal enum Scope { Everyone, Controller, Opponents }

    internal sealed record Program(string Text, bool Other, Scope Who, Func<MatchState, CardInstanceId, bool> Subject, int Power,
        int Toughness, IReadOnlyList<string> Keywords)
    {
        /// <summary>"~ gets +1/+1 as long as ...": only the source itself, and only while the condition holds.</summary>
        internal bool OnlySelf { get; init; }
        internal Func<MatchState, CardInstance, bool>? Condition { get; init; }
        /// <summary>"~ gets +1/+1 for each artifact you control": the bonus counts this many times (from the source).</summary>
        internal ForEachCount.Count? Times { get; init; }
        /// <summary>"As long as ~ is in your graveyard and you control a Mountain, ...": functions only from its owner's graveyard.</summary>
        internal bool FromGraveyard { get; init; }
        /// <summary>"Creatures of the chosen type get +1/+1": recipients must match the source's chosen creature type.</summary>
        internal bool ChosenTypeSubject { get; init; }
        /// <summary>"Creatures you control of the chosen color get +1/+1" (Caged Sun): recipients must have the source's chosen color.</summary>
        internal bool ChosenColorSubject { get; init; }
        /// <summary>"Other artifacts you control have ward {2}": the granted Ward cost, read live by the targeting check.</summary>
        internal string? WardCost { get; init; }
        /// <summary>"... and can't block as long as ..." (conditional self restriction).</summary>
        internal bool CantBlock { get; init; }
        /// <summary>"... and can't attack [or block] as long as ..." (conditional self restriction).</summary>
        internal bool CantAttack { get; init; }
        /// <summary>"... and attacks each turn/combat if able as long as ..." (conditional attack requirement).</summary>
        internal bool MustAttack { get; init; }
        /// <summary>"As long as ..., ~ and land creatures you control get +2/+2": the source is a recipient besides the group.</summary>
        internal bool AlsoSelf { get; init; }
    }

    [GeneratedRegex(@"\A(?<self>.+?) is in your graveyard(?: and (?<rest>.+))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex InGraveyard();

    [GeneratedRegex(@"\A(?<who>.+?) (?:gets (?:an additional )?(?<p>[+-]\d+)/(?<t>[+-]\d+)(?: and has (?<kw2>[a-z0-9{}, ]+)| and (?<restr>can't attack or block|can't block|can't attack|attacks each (?:turn|combat) if able))?|has (?<kw>[a-z0-9{}, ]+)) as long as (?<cond>.+)\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex SelfConditional();

    [GeneratedRegex(@"\A(?<who>you|an opponent) controls? (?:(?<another>another)|a|an) (?<what>[A-Za-z -]+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlCondition();

    /// <summary>"~ gets +2/+2 as long as you control a Forest.", "~ has flying as long as it's attacking."</summary>
    internal static Program? ReadSelf(string line, string name)
    {
        var text = AbilityWords.Strip(line.Trim());
        while (TrailingReminder().Match(text) is { Success: true } reminder && reminder.Index > 0) text = text[..reminder.Index].TrimEnd();
        // "~ gets +1/+1 for each artifact you control.": a characteristic count read from the board whenever asked.
        if (SelfForEach().Match(text) is { Success: true } forEach)
        {
            var self = forEach.Groups["who"].Value;
            if (self != name && self != "This creature" && !(name.Contains(',') && self == name[..name.IndexOf(',')])) return null;
            return int.TryParse(forEach.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var eachPower)
                && int.TryParse(forEach.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var eachToughness)
                && eachPower != 0 | eachToughness != 0 && ForEachCount.Read(forEach.Groups["what"].Value, name) is { } times
                ? new Program(text, false, Scope.Everyone, (_, _) => true, eachPower, eachToughness, []) { OnlySelf = true, Condition = (_, _) => true, Times = times }
                : null;
        }
        // "During your turn, ~ has first strike." and "Max speed -- ~ gets +1/+0." are the same conditional
        // sentence with their condition first, in speed's own words.
        // "~ has hexproof unless it's attacking or blocking." is the conditional sentence with the negated condition.
        if (text.EndsWith(" unless it's attacking or blocking.", StringComparison.Ordinal))
            text = text[..^" unless it's attacking or blocking.".Length] + " as long as it's neither attacking nor blocking.";
        if (text.StartsWith("During your turn, ", StringComparison.Ordinal))
            text = text["During your turn, ".Length..].TrimEnd('.') + " as long as it's your turn.";
        else if (text.StartsWith("Max speed -- ", StringComparison.Ordinal) || text.StartsWith("Max speed — ", StringComparison.Ordinal))
        {
            var prefixLength = text.StartsWith("Max speed -- ", StringComparison.Ordinal) ? "Max speed -- ".Length : "Max speed — ".Length;
            text = text[prefixLength..].TrimEnd('.') + " as long as you have max speed.";
        }
        // "As long as <condition>, ~ gets +1/+1 [and has flying]." is the same sentence with the condition first; there the
        // source may be called "it" ("As long as ~ is equipped, it gets +1/+1 and has first strike").
        var leadingForm = LeadingCondition().Match(text) is { Success: true } leading;
        if (leadingForm)
        {
            var conditionFirst = LeadingCondition().Match(text);
            text = $"{conditionFirst.Groups["rest"].Value[..^1]} as long as {conditionFirst.Groups["cond"].Value}.";
        }
        if (SelfConditional().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who != "This creature" && who != "this creature" && !(leadingForm && who == "it")
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        var keywordText = match.Groups["kw"].Success ? match.Groups["kw"].Value : match.Groups["kw2"].Success ? match.Groups["kw2"].Value : null;
        IReadOnlyList<string> keywords = [];
        string? selfWardCost = null;
        if (keywordText is not null)
        {
            if (KeywordList(keywordText) is not { } read) return null;
            keywords = read.Keywords;
            selfWardCost = read.WardCost;
        }
        int power = 0, toughness = 0;
        if (match.Groups["p"].Success
            && (!int.TryParse(match.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out power)
                || !int.TryParse(match.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out toughness)))
            return null;
        if ((ReadCondition(match.Groups["cond"].Value, name) ?? InterveningIfGate.ReadStateCondition(match.Groups["cond"].Value, name))
            is not { } condition) return null;
        var restriction = match.Groups["restr"].Value;
        return new Program(text, false, Scope.Everyone, (_, _) => true, power, toughness, keywords)
        {
            OnlySelf = true, Condition = condition, WardCost = selfWardCost,
            CantBlock = restriction is "can't block" or "can't attack or block",
            CantAttack = restriction is "can't attack" or "can't attack or block",
            MustAttack = restriction is "attacks each turn if able" or "attacks each combat if able",
        };
    }

    [GeneratedRegex(@"\AAs long as (?<cond>[^,]+), (?<rest>.+\.)\z", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingCondition();

    [GeneratedRegex(@"\A(?<who>.+?) gets (?<p>[+-]\d+)/(?<t>[+-]\d+) for each (?<what>[^.,]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfForEach();

    [GeneratedRegex(@"\A(?<rest>.+) as long as (?<cond>[^,]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingCondition();

    [GeneratedRegex(@"\A~ has (?<n>\w+) or more (?<kind>[a-z]+|[+-]\d+/[+-]\d+) counters? on it\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceCounterCount();

    // "there are no arrowhead counters on Serrated Arrows" (Serrated Arrows' upkeep).
    [GeneratedRegex(@"\Athere are no (?<kind>[a-z]+) counters? on (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex NoSourceCounters();

    // "Erg Raiders didn't attack this turn" (Erg Raiders' end step).
    [GeneratedRegex(@"\A(?<who>.+?) didn't attack this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceDidNotAttackThisTurn();

    // "enchanted land is a basic Mountain" (Goblin Caves, Goblin Shrine).
    [GeneratedRegex(@"\Aenchanted (?:creature|land|artifact|enchantment|permanent) is a basic (?<land>Plains|Island|Swamp|Mountain|Forest)\z", RegexOptions.CultureInvariant)]
    private static partial Regex EnchantedIsBasicLand();

    /// <summary>
    /// "As long as it's your turn, creatures you control get +2/+0." / "Other creatures you control get +2/+2 as long as seven
    /// or more cards are in your graveyard.": a group static that applies only while its condition holds (CR 611.3a).
    /// </summary>
    internal static Program? ReadConditionalGroup(string line, string name)
    {
        var text = AbilityWords.Strip(line.Trim());
        while (TrailingReminder().Match(text) is { Success: true } reminder && reminder.Index > 0) text = text[..reminder.Index].TrimEnd();
        string rest, condition;
        if (text.StartsWith("Max speed -- ", StringComparison.Ordinal) || text.StartsWith("Max speed — ", StringComparison.Ordinal))
        {
            var prefixLength = text.StartsWith("Max speed -- ", StringComparison.Ordinal) ? "Max speed -- ".Length : "Max speed — ".Length;
            (rest, condition) = (text[prefixLength..], "you have max speed");
        }
        else if (text.StartsWith("During your turn, ", StringComparison.Ordinal))
            (rest, condition) = (text["During your turn, ".Length..], "it's your turn");
        else if (LeadingCondition().Match(text) is { Success: true } leading)
            (rest, condition) = (leading.Groups["rest"].Value, leading.Groups["cond"].Value);
        else if (TrailingCondition().Match(text) is { Success: true } trailing)
            (rest, condition) = (trailing.Groups["rest"].Value + ".", trailing.Groups["cond"].Value);
        else return null;
        var alsoSelf = false;
        if (name.Length > 0 && rest.StartsWith(name + " and ", StringComparison.Ordinal)) { rest = rest[(name.Length + " and ".Length)..]; alsoSelf = true; }
        rest = char.ToUpperInvariant(rest[0]) + rest[1..];
        // "~ is in your graveyard (and <condition>)": a static that functions from the graveyard (CR 113.6b).
        var fromGraveyard = false;
        if (InGraveyard().Match(condition) is { Success: true } graveyard
            && graveyard.Groups["self"].Value is var self && (self == name || self == "this card"))
        {
            fromGraveyard = true;
            if (!graveyard.Groups["rest"].Success)
                return Read(rest) is { OnlySelf: false } always ? always with { Text = text, Condition = (_, _) => true, FromGraveyard = true } : null;
            condition = graveyard.Groups["rest"].Value;
        }
        if (Read(rest) is not { OnlySelf: false } group
            || (ReadCondition(condition, name) ?? InterveningIfGate.ReadStateCondition(condition, name)) is not { } holds) return null;
        return group with { Text = text, Condition = holds, FromGraveyard = fromGraveyard, AlsoSelf = alsoSelf };
    }

    // "<name> is untapped" is the source's own state: the same condition as "it's untapped".
    private static string SourceCondition(string condition, string name)
    {
        foreach (var subject in new[] { name, "this creature", "this enchantment", "this artifact", "this permanent" })
            if (condition.StartsWith(subject + " is ", StringComparison.Ordinal))
                return "it's " + condition[(subject.Length + " is ".Length)..];
        return condition;
    }

    [GeneratedRegex(@"\A(?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more cards are in your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardCount();

    [GeneratedRegex(@"\Athere are (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more cards in your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex MoreCardsInGraveyard();

    [GeneratedRegex(@"\Athere are (?<n>two|three|four|five|six|seven|eight) or more card types among cards in your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardTypes();

    [GeneratedRegex(@"\A(?<who>you have|an opponent has) (?<n>\d+) or (?<dir>more|less) life\z", RegexOptions.CultureInvariant)]
    private static partial Regex LifeCondition();

    [GeneratedRegex(@"\Aan opponent has (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more cards in their graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentGraveyard();

    private static readonly HashSet<string> CardTypeNames = new(StringComparer.Ordinal)
    {
        MagicCardTypes.Artifact, MagicCardTypes.Creature, MagicCardTypes.Enchantment, MagicCardTypes.Instant, MagicCardTypes.Land,
        MagicCardTypes.Sorcery, "Planeswalker", "Battle", "Kindred", "Tribal",
    };

    [GeneratedRegex(@"\Ayou control (?<n>two|three|four|five|six|seven|eight|\d+) or more (?<what>artifacts|creatures|enchantments|lands)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlCount();

    private static int? CountWord(string word) => word switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
    };

    [GeneratedRegex(@"\Ayou have (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or (?:more|fewer) cards in hand\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandCountCondition();

    [GeneratedRegex(@"\Athere are (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more (?:instant and/or sorcery cards in your graveyard|mana values among cards in your graveyard)\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardThreshold();
    [GeneratedRegex(@"\Ayou've drawn (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more cards this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex DrawnThisTurnCondition();
    [GeneratedRegex(@"\Ayou've cast (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more noncreature spells this turn\z", RegexOptions.CultureInvariant)]
    private static partial Regex CastNoncreatureSpellsCondition();

    private static Func<MatchState, CardInstance, bool>? Condition(string condition)
    {
        if (condition == "you have more cards in hand than each opponent")
            return (state, source) =>
            {
                var mine = state.Zone(ZoneId.Of(ZoneKind.Hand, source.Controller)).Order.Count;
                return state.Players.Where(player => player.Id != source.Controller && !player.HasLost)
                    .All(player => mine > state.Zone(ZoneId.Of(ZoneKind.Hand, player.Id)).Order.Count);
            };
        if (HandCountCondition().Match(condition) is { Success: true } hand
            && CountWord(hand.Groups["n"].Value) is { } handCount)
        {
            var atMost = condition.Contains(" or fewer ", StringComparison.Ordinal);
            return (state, source) =>
            {
                var count = state.Zone(ZoneId.Of(ZoneKind.Hand, source.Controller)).Order.Count;
                return atMost ? count <= handCount : count >= handCount;
            };
        }
        if (GraveyardThreshold().Match(condition) is { Success: true } threshold
            && CountWord(threshold.Groups["n"].Value) is { } thresholdCount)
        {
            if (condition.Contains("instant and/or sorcery cards", StringComparison.Ordinal))
                return (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order.Count(id =>
                {
                    var definition = state.Cards.GetDefinition(id);
                    return definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery);
                }) >= thresholdCount;
            return (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order
                .Select(id => MagicPermanentManaValue.OfDefinition(state.Cards.GetDefinition(id))).Distinct().Count() >= thresholdCount;
        }
        if (DrawnThisTurnCondition().Match(condition) is { Success: true } drawn
            && CountWord(drawn.Groups["n"].Value) is { } drawnCount)
            return (state, source) => state.Player(source.Controller).Resources[InterveningIfGate.CardsDrawnTurnKey] >= drawnCount;
        if (CastNoncreatureSpellsCondition().Match(condition) is { Success: true } cast
            && CountWord(cast.Groups["n"].Value) is { } castCount)
            return (state, source) => SpellCastCounts.OfPlayer(state, source.Controller, true, state.TurnNumber) >= castCount;
        // Threshold, Metalcraft and Hellbent conditions (counted on the controller's zones and permanents).
        if (GraveyardCount().Match(condition) is { Success: true } graveyard && CountWord(graveyard.Groups["n"].Value) is { } cards)
            return (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order.Count >= cards;
        if (ControlCount().Match(condition) is { Success: true } controlled && CountWord(controlled.Groups["n"].Value) is { } count)
        {
            var type = controlled.Groups["what"].Value switch
            {
                "artifacts" => MagicCardTypes.Artifact, "creatures" => MagicCardTypes.Creature,
                "enchantments" => MagicCardTypes.Enchantment, _ => MagicCardTypes.Land,
            };
            return (state, source) => state.Battlefields.Count(permanent => permanent.Controller == source.Controller
                && MagicRules.HasCurrentType(state, permanent.Id, type)) >= count;
        }
        if (MoreCardsInGraveyard().Match(condition) is { Success: true } more && CountWord(more.Groups["n"].Value) is { } many)
            return (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order.Count >= many;
        // Delirium (CR 207.2c): card types among cards in your graveyard.
        if (GraveyardTypes().Match(condition) is { Success: true } types && CountWord(types.Groups["n"].Value) is { } kinds)
            return (state, source) => state.Zone(ZoneId.Of(ZoneKind.Graveyard, source.Controller)).Order
                .SelectMany(id => state.Cards.GetDefinition(id).Types).Where(type => CardTypeNames.Contains(type)).Distinct().Count() >= kinds;
        if (LifeCondition().Match(condition) is { Success: true } life && int.TryParse(life.Groups["n"].Value, out var total))
        {
            var lifeOfOpponent = life.Groups["who"].Value == "an opponent has";
            var atLeast = life.Groups["dir"].Value == "more";
            return (state, source) => state.Players.Where(player => !player.HasLost
                    && (lifeOfOpponent ? player.Id != source.Controller : player.Id == source.Controller))
                .Any(player => atLeast ? player.Life >= total : player.Life <= total);
        }
        if (OpponentGraveyard().Match(condition) is { Success: true } theirs && CountWord(theirs.Groups["n"].Value) is { } pile)
            return (state, source) => state.Players.Any(player => player.Id != source.Controller && !player.HasLost
                && state.Zone(ZoneId.Of(ZoneKind.Graveyard, player.Id)).Order.Count >= pile);
        if (condition == "you have no cards in hand")
            return (state, source) => state.Zone(ZoneId.Of(ZoneKind.Hand, source.Controller)).Order.Count == 0;
        switch (condition)
        {
            case "it's untapped": return (_, source) => !source.IsTapped;
            case "it's tapped": return (_, source) => source.IsTapped;
            case "it's attacking": return (_, source) => source.IsAttacking;
            case "it's neither attacking nor blocking":
                return (state, source) => !source.IsAttacking && !state.Battlefields.Any(attacker => attacker.BlockedBy.Contains(source.Id));
            case "it's your turn": return (state, source) => state.IsActivePlayer(source.Controller);
            case "it's not your turn": return (state, source) => !state.IsActivePlayer(source.Controller);
            case "it's enchanted": return (state, source) => Attached(state, source, "Aura");
            case "it's equipped": return (state, source) => Attached(state, source, "Equipment");
            case "it's monstrous": return (_, source) => source.Tags.Contains(GrowSourceEffect.MonstrousTag);
            case "it's blocking": return (state, source) => state.Battlefields.Any(attacker => attacker.BlockedBy.Contains(source.Id));
            case "it's renowned": return (_, source) => source.HasTurnBound(RenownEffect.Marker);
            case "it has a +1/+1 counter on it":
                return (_, source) => source.Counters.Any(c => c.Type == MagicCounters.PlusOnePlusOne && c.Amount > 0);
        }
        if (ControlCondition().Match(condition) is not { Success: true } match || Permanent(match.Groups["what"].Value) is not { } kind) return null;
        var opponent = match.Groups["who"].Value == "an opponent";
        var another = match.Groups["another"].Success;
        return (state, source) => state.Battlefields.Any(permanent =>
            (opponent ? permanent.Controller != source.Controller : permanent.Controller == source.Controller)
            && (!another || permanent.Id != source.Id) && kind(state, permanent.Id));
    }

    [GeneratedRegex(@"\A(?<who>you|an opponent) controls? (?<another>another )?(?:a|an) (?<what>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ControlSubjectCondition();

    [GeneratedRegex(@"\A(?:no opponent controls|an opponent controls no) (?:a |an )?(?<what>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex NoOpponentControls();

    [GeneratedRegex(@"\Ayou control no (?<plural>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex YouControlNo();

    /// <summary>
    /// A condition about the source's controller's game, as an intervening "if" clause or a static "as long as" clause:
    /// the static conditions plus "you control a creature with power 4 or greater" (any generic permanent description) and
    /// "an opponent controls more lands than you".
    /// </summary>
    // "the top card of your library is black" / "is a creature card" / "is a land card" / "is a Goblin card".
    [GeneratedRegex(@"\Athe top card of your library is (?<what>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex TopCardIs();

    private static Func<CardDefinition, bool>? TopCardKindTest(string what)
    {
        var kind = what.Trim();
        if (kind.StartsWith("an ", StringComparison.Ordinal)) kind = kind[3..];
        else if (kind.StartsWith("a ", StringComparison.Ordinal)) kind = kind[2..];
        if (kind.EndsWith(" card", StringComparison.Ordinal)) kind = kind[.." card".Length].TrimEnd();
        return kind switch
        {
            "white" or "blue" or "black" or "red" or "green" => definition =>
                HybridMana.WithHybridColors(definition.ManaColors, definition.PrintedManaCost)
                    .Contains(char.ToUpperInvariant(kind[0]) + kind[1..], StringComparer.OrdinalIgnoreCase),
            "artifact or creature" => definition =>
                definition.HasType(MagicCardTypes.Artifact) || definition.HasType(MagicCardTypes.Creature),
            _ => TopCardsPickEffect.KindMatcher(kind),
        };
    }

    internal static Func<MatchState, CardInstance, bool>? ReadCondition(string condition, string name)
    {
        if (TopCardIs().Match(condition) is { Success: true } topCard && TopCardKindTest(topCard.Groups["what"].Value) is { } topTest)
            return (state, source) =>
            {
                var library = state.Zone(ZoneId.Of(ZoneKind.Library, source.Controller));
                return library.Order.Count > 0 && topTest(state.Cards.GetDefinition(library.Top()));
            };
        if (Condition(SourceCondition(condition, name)) is { } known) return known;
        var self = condition.StartsWith(name + " ", StringComparison.Ordinal) ? "~" + condition[name.Length..]
            : condition.StartsWith("this creature ", StringComparison.Ordinal) ? "~" + condition["this creature".Length..]
            : condition.StartsWith("this permanent ", StringComparison.Ordinal) ? "~" + condition["this permanent".Length..]
            : condition.StartsWith("this artifact ", StringComparison.Ordinal) ? "~" + condition["this artifact".Length..]
            : condition.StartsWith("it ", StringComparison.Ordinal) ? "~" + condition["it".Length..] : condition;
        switch (self)
        {
            // CR 702.33d: the permanent keeps its kicked tag (Kicker.Tag) until it leaves the battlefield.
            case "~ was kicked": return (_, source) => source.Tags.Contains(Kicker.Tag);
            // CR 702.166b: a bargained permanent carries the kicked tag too (Bargain casts carry the kicker choice).
            case "~ was bargained": return (_, source) => source.Tags.Contains(Kicker.Tag);
            case "~ is tapped": return (_, source) => source.IsTapped;
            case "~ is untapped": return (_, source) => !source.IsTapped;
        }
        // "~ has seven or more quest counters on it" (Beastmaster Ascension).
        if (SourceCounterCount().Match(self) is { Success: true } counters
            && CountWord(counters.Groups["n"].Value) is { } counterFloor)
            return (_, source) => source.CounterTotal(counters.Groups["kind"].Value) >= counterFloor;
        // "there are no arrowhead counters on Serrated Arrows" (Serrated Arrows' upkeep).
        if (NoSourceCounters().Match(condition) is { Success: true } empty
            && (empty.Groups["who"].Value == name || empty.Groups["who"].Value is "~" or "it"
                or "this artifact" or "this permanent" or "this land"
                || name.Contains(',') && empty.Groups["who"].Value == name[..name.IndexOf(',')]))
            return (_, source) => source.CounterTotal(empty.Groups["kind"].Value) == 0;
        // "Erg Raiders didn't attack this turn": the attack stamp is absent this turn.
        if (SourceDidNotAttackThisTurn().Match(condition) is { Success: true } satOut
            && (satOut.Groups["who"].Value == name || satOut.Groups["who"].Value is "~" or "it" or "this creature"
                || name.Contains(',') && satOut.Groups["who"].Value == name[..name.IndexOf(',')]))
            return (state, source) => !source.TurnBound.Any(mark => mark.Kind == AttackedThisTurnCondition.Kind
                && mark.ExpiresOnTurn == state.TurnNumber);
        // "enchanted land is a basic Mountain": the Aura's host currently is that basic land.
        if (EnchantedIsBasicLand().Match(condition) is { Success: true } hostLand)
        {
            var landType = hostLand.Groups["land"].Value;
            return (state, source) => source.AttachedTo is { } host
                && state.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield }
                && MagicRules.HasCurrentSubtype(state, host, landType)
                && MagicRules.HasCurrentSupertype(state, host, "Basic");
        }
        switch (condition)
        {
            case "you're the monarch" or "you are the monarch":
                return (state, source) => state.Player(source.Controller).Resources[RoyalDesignations.Monarch] == 1;
            case "you have the initiative":
                return (state, source) => state.Player(source.Controller).Resources[RoyalDesignations.Initiative] == 1;
            case "you've completed a dungeon" or "you have completed a dungeon":
                return (state, source) => DungeonRules.HasCompleted(state.Player(source.Controller), null);
            case "you have max speed":
                return (state, source) => SpeedRules.HasMaxSpeed(state, source.Controller);
        }
        if ((condition.StartsWith("you've completed ", StringComparison.Ordinal)
                ? condition["you've completed ".Length..]
                : condition.StartsWith("you have completed ", StringComparison.Ordinal)
                ? condition["you have completed ".Length..] : null) is { } dungeon
            && DungeonRules.KindByName(dungeon) is { } kind)
            return (state, source) => DungeonRules.HasCompleted(state.Player(source.Controller), kind);
        // "no opponent controls a white or blue creature": no permanent of an opponent fits the description.
        if (NoOpponentControls().Match(condition) is { Success: true } none
            && (PermanentSubject.Read(none.Groups["what"].Value)
                ?? (ForEachCount.SingularSubject(none.Groups["what"].Value) is { } singular ? PermanentSubject.Read(singular) : null)) is { } fits)
            return (state, source) => !state.Battlefields.Any(permanent => permanent.Controller != source.Controller
                && fits(state, permanent, source.Controller));
        // "you control no Snakes" / "you control no other creatures": the count of that description is zero.
        if (YouControlNo().Match(condition) is { Success: true } zero
            && ForEachCount.ReadNumberOf(zero.Groups["plural"].Value + " you control", name) is { } count)
            return (state, source) => count(state, source) == 0;
        if (condition is "no creatures are on the battlefield" or "there are no creatures on the battlefield")
            return (state, _) => !state.Battlefields.Any(permanent => MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature));
        if (condition == "an opponent controls more lands than you")
            return (state, source) => state.Players.Any(player => player.Id != source.Controller && !player.HasLost
                && Lands(state, player.Id) > Lands(state, source.Controller));
        if (ControlSubjectCondition().Match(condition) is { Success: true } control && PermanentSubject.Read(control.Groups["what"].Value) is { } test)
        {
            var opponent = control.Groups["who"].Value == "an opponent";
            var another = control.Groups["another"].Success;
            return (state, source) => state.Battlefields.Any(permanent =>
                (opponent ? permanent.Controller != source.Controller : permanent.Controller == source.Controller)
                && (!another || permanent.Id != source.Id) && test(state, permanent, source.Controller));
        }
        return null;
    }

    private static int Lands(MatchState state, PlayerId player) =>
        state.Battlefields.Count(permanent => permanent.Controller == player && MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Land));

    private static bool Attached(MatchState state, CardInstance source, string subtype) => state.Battlefields.Any(attachment =>
        attachment.AttachedTo == source.Id && MagicRules.HasCurrentSubtype(state, attachment.Id, subtype));

    // "Forest", "artifact", "creature", "Gate", "Dinosaur": a card type or a subtype of a current permanent.
    private static Func<MatchState, CardInstanceId, bool>? Permanent(string what)
    {
        // "nontoken red permanent": the token exclusion rides along.
        if (what.StartsWith("nontoken ", StringComparison.Ordinal) && Permanent(what["nontoken ".Length..]) is { } inward)
            return (state, id) => !state.Cards.Get(id).IsToken && inward(state, id);
        // "blue creature", "white or black permanent", "green permanent"
        var words = what.Split(' ');
        if (words.Length >= 2 && words[^1] is "creature" or "permanent")
        {
            var colors = words[..^1].Where(word => word != "or").Select(word => Colors.GetValueOrDefault(Capitalized(word))).ToArray();
            if (colors.Length > 0 && colors.All(color => color is not null) && words[..^1].Count(w => w != "or") == colors.Length
                && (words.Length == 2 || words.Length == 4 && words[1] == "or"))
            {
                var creature = words[^1] == "creature";
                return (state, id) => (!creature || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))
                    && colors.Any(color => MagicRules.HasCurrentColor(state, id, color!));
            }
            if (words.Length == 2 && Permanent(words[0]) is { } inner && words[1] == "creature")
                return (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && inner(state, id);
        }
        var type = new[] { MagicCardTypes.Artifact, MagicCardTypes.Creature, MagicCardTypes.Enchantment, MagicCardTypes.Land, "Planeswalker" }
            .FirstOrDefault(t => t.Equals(what, StringComparison.OrdinalIgnoreCase));
        if (type is not null) return (state, id) => MagicRules.HasCurrentType(state, id, type);
        if (what.Length == 0 || !char.IsUpper(what[0]) || what.Contains(' ')) return null;
        if (new[] { "Plains", "Island", "Swamp", "Mountain", "Forest", "Gate", "Desert", "Cave", "Town" }.Contains(what)
            || CreatureTypes.All.Contains(what, StringComparer.Ordinal))
            return (state, id) => MagicRules.HasCurrentSubtype(state, id, what);
        return null;
    }

    // Keywords whose current-value checks consult this class (HasBlockingKeyword, SourceHasDamageKeyword, HasHaste,
    // target protection, vigilance on attack).
    private static readonly Dictionary<string, string> Keywords = new(StringComparer.Ordinal)
    {
        ["flying"] = MagicKeywords.Flying, ["reach"] = MagicKeywords.Reach, ["first strike"] = MagicKeywords.FirstStrike,
        ["double strike"] = MagicKeywords.DoubleStrike, ["trample"] = MagicKeywords.Trample, ["lifelink"] = MagicKeywords.Lifelink,
        ["deathtouch"] = MagicKeywords.Deathtouch, ["haste"] = MagicKeywords.Haste, ["vigilance"] = MagicKeywords.Vigilance,
        ["shroud"] = MagicKeywords.Shroud, ["hexproof"] = MagicKeywords.Hexproof, ["indestructible"] = MagicKeywords.Indestructible,
        ["menace"] = MagicKeywords.Menace, ["fear"] = MagicKeywords.Fear, ["intimidate"] = MagicKeywords.Intimidate,
        ["defender"] = MagicKeywords.Defender,
        // Landwalk is asked through HasBlockingKeyword (MagicRules.HasLandwalkAgainst).
        ["plainswalk"] = MagicKeywords.Plainswalk, ["islandwalk"] = MagicKeywords.Islandwalk, ["swampwalk"] = MagicKeywords.Swampwalk,
        ["mountainwalk"] = MagicKeywords.Mountainwalk, ["forestwalk"] = MagicKeywords.Forestwalk,
    };

    private static readonly Dictionary<string, string> Colors = new(StringComparer.Ordinal)
    {
        ["White"] = "W", ["Blue"] = "U", ["Black"] = "B", ["Red"] = "R", ["Green"] = "G",
    };

    internal static Program? Read(string line, string name = "")
    {
        var text = line.Trim();
        while (TrailingReminder().Match(text) is { Success: true } reminder && reminder.Index > 0) text = text[..reminder.Index].TrimEnd();
        if (text == "Each creature you control can block an additional creature each combat.")
            return new Program(text, false, Scope.Controller, (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature), 0, 0, []);
        int power = 0, toughness = 0;
        IReadOnlyList<string> keywords = [];
        string? wardCost = null;
        ForEachCount.Count? times = null;
        Match match;
        if ((match = Boost().Match(text)).Success)
        {
            if (!int.TryParse(match.Groups["p"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                    System.Globalization.CultureInfo.InvariantCulture, out power)
                || !int.TryParse(match.Groups["t"].Value, System.Globalization.NumberStyles.AllowLeadingSign,
                    System.Globalization.CultureInfo.InvariantCulture, out toughness)) return null;
            if (match.Groups["each"].Success
                && ForEachCount.Read(match.Groups["each"].Value, name) is not { } counted) return null;
            else if (match.Groups["each"].Success) times = ForEachCount.Read(match.Groups["each"].Value, name);
            if (match.Groups["kw"].Success)
            {
                if (KeywordList(match.Groups["kw"].Value) is not { } boosted) return null;
                keywords = boosted.Keywords;
                wardCost = boosted.WardCost;
            }
        }
        else if ((match = Grant().Match(text)).Success)
        {
            if (KeywordList(match.Groups["kw"].Value) is not { } granted) return null;
            keywords = granted.Keywords;
            wardCost = granted.WardCost;
        }
        else return null;
        var all = match.Groups["all"].Value.Trim();
        // "Each creature you control ..." is "Creatures you control ..."; "Each other creature ..." is "Other creatures ...".
        if (all.StartsWith("Each", StringComparison.Ordinal))
        {
            if (match.Groups["scope"].Value.Length == 0 || match.Groups["subject"].Value.EndsWith('s')) return null;
            all = all == "Each other" ? "Other" : "All";
        }
        var subjectText = match.Groups["all"].Value.StartsWith("Each", StringComparison.Ordinal)
            ? match.Groups["subject"].Value + "s" : match.Groups["subject"].Value;
        if (Subject(subjectText) is not { } subject) return null;
        // "Other creatures you control with flying get +1/+1.": the keyword the recipients must have right now.
        if (match.Groups["with"].Value.StartsWith("a +1/+1 counter on ", StringComparison.Ordinal)
            || match.Groups["with"].Value.Contains("+1/+1 counters on", StringComparison.Ordinal))
        {
            // "Each creature you control with a +1/+1 counter on it has trample.": the recipients carry a +1/+1 counter now.
            var counted = subject;
            subject = (state, id) => counted(state, id) && state.Cards.Get(id).CounterTotal(MagicCounters.PlusOnePlusOne) > 0;
        }
        else if (match.Groups["with"].Value is "a counter on it" or "a counter on them" or "counters on them" or "counters on it")
        {
            // "Each creature you control with a counter on it has ward {1}." (Cathedral Acolyte).
            var counted = subject;
            subject = (state, id) => counted(state, id) && state.Cards.Get(id).Counters.Any(counter => counter.Amount > 0);
        }
        else if (match.Groups["with"].Success)
        {
            if (!Keywords.TryGetValue(match.Groups["with"].Value, out var required) || keywords.Contains(required)) return null;
            var plain = subject;
            subject = (state, id) => plain(state, id) && MagicRules.HasBlockingKeyword(state, state.Cards.Get(id), required);
        }
        if (match.Groups["that"].Success)
        {
            var qualifier = match.Groups["that"].Value.Trim();
            var plain = subject;
            if (qualifier == "that are enchanted")
                subject = (state, id) => plain(state, id) && state.Battlefields.Any(aura =>
                    aura.AttachedTo == id && aura.Id != id && !aura.IsFaceDown && AuraAttachment.IsAura(state.Cards.GetDefinition(aura.Id)));
            else if (qualifier.StartsWith("that's ", StringComparison.Ordinal))
            {
                var types = qualifier["that's ".Length..]
                    .Split([", or ", ", ", " or "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(piece => piece.StartsWith("a ", StringComparison.Ordinal) ? piece[2..]
                        : piece.StartsWith("an ", StringComparison.Ordinal) ? piece[3..] : piece)
                    .ToArray();
                if (types.Length == 0 || types.Any(type => !CreatureTypes.All.Contains(type, StringComparer.Ordinal))) return null;
                subject = (state, id) => plain(state, id) && types.Any(type => MagicRules.HasCurrentSubtype(state, id, type));
            }
            else return null;
        }
        var scope = match.Groups["scope"].Value.Trim() switch
        {
            "you control" => Scope.Controller,
            "your opponents control" => Scope.Opponents,
            _ => Scope.Everyone,
        };
        // "Creatures get +1/+1" with no scope and no "All" is not printed; refuse the unusual shape rather than guess.
        if (scope == Scope.Everyone && all.Length == 0 && match.Groups["subject"].Value is "creatures" or "Creatures") return null;
        return new Program(text, all == "Other", scope, subject, power, toughness, keywords)
        {
            ChosenTypeSubject = match.Groups["chosen"].Success,
            ChosenColorSubject = match.Groups["chosenColor"].Success,
            Times = times,
            WardCost = wardCost,
        };
    }

    private static (IReadOnlyList<string> Keywords, string? WardCost)? KeywordList(string list)
    {
        if (!Ward.TrySplitKeywordList(list, out var remaining, out var wardCost)) return null;
        var keywords = new List<string>();
        if (!string.IsNullOrWhiteSpace(remaining))
        {
            var parts = remaining.Split([", and ", ", ", " and "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                if (!Keywords.TryGetValue(part, out var keyword)) return null;
                keywords.Add(keyword);
            }
        }
        return keywords.Count > 0 || wardCost is not null ? (keywords, wardCost) : null;
    }

    // "creatures", "<Adjective> creatures" (a color, artifact, legendary, attacking, tapped, untapped, a creature type) or
    // "<Creature type plural>" ("Slivers", "Elves").
    private static Func<MatchState, CardInstanceId, bool>? Subject(string subject)
    {
        bool Creature(MatchState state, CardInstanceId id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);
        if (subject is "creatures" or "Creatures") return Creature;
        // "Mounts and Vehicles you control get +1/+1." (Cloudspire Captain, Kolodin's haste grant).
        if (subject is "Mounts and Vehicles" or "Mounts or Vehicles")
            return (state, id) => MagicRules.HasCurrentSubtype(state, id, "Mount")
                || MagicRules.HasCurrentType(state, id, "Vehicle");
        // "Artifacts you control have ward {1}.", "Permanents you control have ward {2}.",
        // "Each legendary permanent you control has ward {2}." and their kindred forms.
        if (subject is "artifacts" or "Artifacts")
            return (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact);
        if (subject is "enchantments" or "Enchantments")
            return (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment);
        if (subject is "lands" or "Lands")
            return (state, id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Land);
        if (subject is "permanents" or "Permanents")
            return (_, _) => true;
        if (subject is "legendary permanents" or "Legendary permanents")
            return (state, id) => MagicRules.HasCurrentType(state, id, "Legendary");
        if (subject is "legendary creatures" or "Legendary creatures")
            return (state, id) => Creature(state, id) && MagicRules.HasCurrentType(state, id, "Legendary");
        if (subject is "commanders" or "Commanders")
            return (state, id) => state.Cards.TryGet(id)?.Tags.Contains(CommanderRules.CommanderTag) == true;
        // "Each other Human you control ..." / "Other artifacts you control ...".
        // "Beasts and Birds you control have ward {1}." and "Goblins and Orcs you control have ward {2}.": a union of subjects.
        var unionParts = subject.Split([", or ", ", ", " and ", " or "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (unionParts.Length > 1)
        {
            var tests = unionParts.Select(part => Subject(part) is { } test ? test : null).ToArray();
            return tests.Any(test => test is null) ? null
                : (state, id) => tests.Any(test => test!(state, id));
        }
        var words = subject.Split(' ');
        // "Creatures named Ivory Guardians": the recipients share the printed name.
        if (words.Length >= 3 && words[0] is "Creatures" or "creatures" && words[1] == "named")
        {
            var wanted = string.Join(' ', words[2..]);
            return (state, id) => Creature(state, id)
                && string.Equals(state.Cards.GetDefinition(id).Name, wanted, StringComparison.Ordinal);
        }
        if (words is ["Creature" or "creature", "tokens"])
            return (state, id) => Creature(state, id) && state.Cards.Get(id).IsToken;
        if (words is [var lower, "creatures"] && lower.Length > 0 && char.IsLower(lower[0])) words = [Capitalized(lower), "creatures"];
        if (words is [var adjective, "creatures"])
        {
            if (adjective == "Multicolored")
                return (state, id) => Creature(state, id) && Colors.Values.Count(c => MagicRules.HasCurrentColor(state, id, c)) > 1;
            if (adjective == "Land")
                return (state, id) => Creature(state, id) && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land);
            if (Colors.TryGetValue(adjective, out var color))
                return (state, id) => Creature(state, id) && MagicRules.HasCurrentColor(state, id, color);
            if (adjective.StartsWith("Non", StringComparison.Ordinal) && Colors.TryGetValue(Capitalized(adjective[3..]), out var notColor))
                return (state, id) => Creature(state, id) && !MagicRules.HasCurrentColor(state, id, notColor);
            return adjective switch
            {
                "Artifact" => (state, id) => Creature(state, id) && MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact),
                "Legendary" => (state, id) => Creature(state, id) && MagicRules.HasCurrentType(state, id, "Legendary"),
                "Nonlegendary" => (state, id) => Creature(state, id) && !MagicRules.HasCurrentType(state, id, "Legendary"),
                "Attacking" => (state, id) => Creature(state, id) && state.Cards.Get(id).IsAttacking,
                "Blocking" => (state, id) => Creature(state, id) && state.PhaseContext is MagicCombatContext combat
                    && combat.BlockingCreatures?.Contains(id) == true,
                // "Commander creatures you control ...": the setup-tagged designated commander.
                "Commander" => (state, id) => Creature(state, id)
                    && state.Cards.TryGet(id)?.Tags.Contains(CommanderRules.CommanderTag) == true,
                // "Equipped creatures you control have double strike and haste." (Blacksmith's Talent):
                // an Equipment is attached to it.
                "Equipped" => (state, id) => Creature(state, id) && state.Battlefields.Any(equipment =>
                    equipment.AttachedTo == id && !equipment.IsFaceDown && MagicRules.HasCurrentType(state, equipment.Id, "Equipment")),
                "Tapped" => (state, id) => Creature(state, id) && state.Cards.Get(id).IsTapped,
                "Untapped" => (state, id) => Creature(state, id) && !state.Cards.Get(id).IsTapped,
                _ when CreatureTypes.All.Contains(adjective, StringComparer.Ordinal)
                    => (state, id) => Creature(state, id) && MagicRules.HasCurrentSubtype(state, id, adjective),
                _ => null,
            };
        }
        if (words is [var plural] && CreatureTypes.All.FirstOrDefault(type => Plural(type) == plural) is { } typed)
            return (state, id) => MagicRules.HasCurrentSubtype(state, id, typed);
        // "Attacking Vampires you control have deathtouch and lifelink." (Crossway Troublemakers):
        // an adjective before a plural creature type narrows the recipients.
        if (words is [var lead, var tail] && CreatureTypes.All.FirstOrDefault(type => Plural(type) == tail) is { } tailType)
        {
            Func<MatchState, CardInstanceId, bool>? stateFilter = lead switch
            {
                "Attacking" => (state, id) => state.Cards.Get(id).IsAttacking,
                "Blocking" => (state, id) => state.PhaseContext is MagicCombatContext combat && combat.BlockingCreatures?.Contains(id) == true,
                "Tapped" => (state, id) => state.Cards.Get(id).IsTapped,
                "Untapped" => (state, id) => !state.Cards.Get(id).IsTapped,
                "Legendary" => (state, id) => MagicRules.HasCurrentType(state, id, "Legendary"),
                "Nonlegendary" => (state, id) => !MagicRules.HasCurrentType(state, id, "Legendary"),
                _ => null,
            };
            if (stateFilter is not null)
                return (state, id) => stateFilter(state, id) && MagicRules.HasCurrentSubtype(state, id, tailType);
        }
        // "Zombie tokens you control have flying." (Eternal Skylord, Gleaming Overseer).
        if (words is [var tokenType, "tokens" or "Tokens"] && CreatureTypes.All.Contains(tokenType, StringComparer.Ordinal))
            return (state, id) => state.Cards.Get(id).IsToken && MagicRules.HasCurrentSubtype(state, id, tokenType);
        if (words is ["Creature" or "creature", "tokens" or "Tokens"] or ["creature" or "Creature", "tokens" or "Tokens"])
            return (state, id) => state.Cards.Get(id).IsToken && Creature(state, id);
        return null;
    }

    private static string Capitalized(string word) => char.ToUpperInvariant(word[0]) + word[1..];

    private static string Plural(string type) => type switch
    {
        _ when type.EndsWith("folk", StringComparison.Ordinal) || type is "Kithkin" or "Eldrazi" or "Samurai" or "Djinn" or "Sheep" or "Fish" => type,
        "Elf" => "Elves", "Dwarf" => "Dwarves", "Wolf" => "Wolves", "Werewolf" => "Werewolves",
        _ when type.EndsWith('s') || type.EndsWith("ch", StringComparison.Ordinal) || type.EndsWith('x') => type + "es",
        _ => type + "s",
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Program[]> Cache = new(StringComparer.Ordinal);

    internal static IReadOnlyList<Program> Of(string oracleText, string name = "") =>
        Cache.GetOrAdd(name + "\u0001" + oracleText, _ => Station.Of(oracleText) is { } craft
            ? oracleText.Split('$').Where(line => !craft.BandLines.Contains(line.Trim()))
                .Select(line => Read(line, name) ?? (name.Length > 0 ? ReadSelf(line, name) ?? ReadConditionalGroup(line, name) : null))
                .OfType<Program>().Concat(BandPrograms(craft.Bands.Select(band =>
                    (band.Lines, (Func<MatchState, CardInstance, bool>)((_, source) => source.CounterTotal(Station.Counter) >= band.Min))), name)).ToArray()
            : LevelUp.Of(oracleText) is { } leveler
            ? oracleText.Split('$').Where(line => !leveler.BandLines.Contains(line.Trim()))
                .Select(line => Read(line, name) ?? (name.Length > 0 ? ReadSelf(line, name) ?? ReadConditionalGroup(line, name) : null))
                .OfType<Program>().Concat(LevelBandPrograms(leveler, name)).ToArray()
            : ClassEnchantment.Of(oracleText) is { } classes
            ? oracleText.Split('$').Where(line => !classes.BandLines.Contains(line.Trim()))
                .Select(line => Read(line, name) ?? (name.Length > 0 ? ReadSelf(line, name) ?? ReadConditionalGroup(line, name) : null))
                .OfType<Program>().Concat(BandPrograms(classes.Bands.Select(band =>
                    (band.Lines, (Func<MatchState, CardInstance, bool>)((_, source) => source.CounterTotal(LevelUp.Counter) >= band.Min - 1))), name)).ToArray()
            : oracleText.Split('$')
                .SelectMany(line => ProgramsOfField(line, name))
                .ToArray());

    [GeneratedRegex(@"\A(?<first>.+)\.\s+As long as (?<cond>.+), they also have (?<kw>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TwoSentenceConditional();

    /// <summary>The two halves of a compound conditional static sharing one condition, or null.</summary>
    private static (Program Self, Program Group)? CompoundParts(string line, string name)
    {
        if (name.Length == 0 || LeadingCondition().Match(AbilityWords.Strip(line.Trim())) is not { Success: true } compound)
            return null;
        var cond = compound.Groups["cond"].Value;
        var rest = compound.Groups["rest"].Value.TrimEnd('.');
        for (var at = rest.IndexOf(" and ", StringComparison.Ordinal); at > 0;)
        {
            var left = rest[..at];
            var right = rest[(at + " and ".Length)..];
            if (right.Length > 0
                && ReadSelf($"As long as {cond}, {left}.", name) is { } selfPart
                && ReadConditionalGroup($"As long as {cond}, {right}.", name) is { } groupPart)
                return (selfPart, groupPart);
            at = rest.IndexOf(" and ", at + 1, StringComparison.Ordinal);
        }
        return null;
    }

    /// <summary>Whether a field is the compound conditional form (for the interpreter's skip).</summary>
    internal static bool ReadsCompoundConditional(string line, string name) => CompoundParts(line, name) is not null;

    /// <summary>
    /// One field's programs: the plain reading, or the two-sentence form
    /// "&lt;group&gt; get +X/+Y. As long as &lt;condition&gt;, they also have &lt;keywords&gt;."
    /// (Radiant Destiny), whose second sentence inherits the first's subject.
    /// </summary>
    private static IEnumerable<Program> ProgramsOfField(string line, string name)
    {
        // "Other legendary creatures you control have vigilance and "{T}: ..."": the keyword half (GrantedAbilities grants the quote).
        if (GrantedAbilities.GroupGrantKeywordHalf(line) is { } keywordHalf && GrantedAbilities.IsGroupGrant(line)
            && Read(keywordHalf, name) is { } keywordProgram)
        {
            yield return keywordProgram;
            yield break;
        }
        if (TwoSentenceConditional().Match(line.Trim()) is { Success: true } two
            && Read(two.Groups["first"].Value + ".", name) is { } first
            && (ReadCondition(two.Groups["cond"].Value, name) ?? InterveningIfGate.ReadStateCondition(two.Groups["cond"].Value, name)) is { } holds
            && KeywordGrants.Parse(two.Groups["kw"].Value) is { Count: > 0 } keywords)
        {
            yield return first;
            var inner = first.Condition;
            yield return first with
            {
                Power = 0, Toughness = 0, Keywords = keywords,
                Condition = inner is null ? holds : (state, source) => holds(state, source) && inner(state, source),
            };
            yield break;
        }
        // The Lieutenant statics' stat half: "As long as you control your commander, ~ gets
        // +2/+2 and has "<trigger>"": the quoted trigger is granted to the permanent itself
        // (GrantedAbilities), the conditional stat is read in its self form.
        if (name.Length > 0 && GrantedAbilities.LieutenantSelfStats(line, name) is { } lieutenantStats
            && ReadSelf($"As long as you control your commander, {name} gets {lieutenantStats}.", name) is { } lieutenant)
        {
            yield return lieutenant with { Text = line.Trim() };
            yield break;
        }
        // "As long as <condition>, <self static> and <group static>." (the Lieutenant statics):
        // both halves share the one condition, each read in its conditional form.
        if (CompoundParts(line, name) is { } parts)
        {
            yield return parts.Self with { Text = line.Trim() };
            yield return parts.Group with { Text = line.Trim() };
            yield break;
        }
        if ((Read(line, name) ?? (name.Length > 0 ? ReadSelf(line, name) ?? ReadConditionalGroup(line, name) : null)) is { } single)
            yield return single;
    }

    /// <summary>Whether a field is the two-sentence conditional form ProgramsOfField reads (for the interpreter's skip).</summary>
    internal static bool ReadsTwoSentenceField(string line, string name) =>
        TwoSentenceConditional().Match(line.Trim()) is { Success: true } two
        && Read(two.Groups["first"].Value + ".") is not null
        && (ReadCondition(two.Groups["cond"].Value, name) ?? InterveningIfGate.ReadStateCondition(two.Groups["cond"].Value, name)) is not null
        && KeywordGrants.Parse(two.Groups["kw"].Value) is { Count: > 0 };

    /// <summary>A leveler band's keyword and static lines, each holding only while the source's level counters are in the band.</summary>
    internal static IEnumerable<Program> LevelBandPrograms(LevelUp.Leveler leveler, string name) =>
        BandPrograms(leveler.Bands.Select(band => (band.Lines, (Func<MatchState, CardInstance, bool>)((_, source) => band.Holds(source.CounterTotal(LevelUp.Counter))))), name);

    /// <summary>Keyword and static lines of a band, each holding only while the band's condition on the source holds.</summary>
    internal static IEnumerable<Program> BandPrograms(IEnumerable<(IReadOnlyList<string> Lines, Func<MatchState, CardInstance, bool> Holds)> bands, string name)
    {
        foreach (var (lines, holds) in bands)
        {
            var InBand = holds;
            foreach (var line in lines)
            {
                if (LevelUp.KeywordList(line) is { } keywords)
                {
                    yield return new Program(line, false, Scope.Everyone, (_, _) => true, 0, 0, keywords) { OnlySelf = true, Condition = InBand };
                    continue;
                }
                if ((Read(line, name) ?? (name.Length > 0 ? ReadSelf(line, name) ?? ReadConditionalGroup(line, name) : null)) is not { } program) continue;
                var inner = program.Condition;
                yield return program with { Condition = inner is null ? InBand : (state, source) => InBand(state, source) && inner(state, source) };
            }
        }
    }

    /// <summary>Every band line is a keyword list or a static this reader takes.</summary>
    internal static bool ReadsBandLines(IEnumerable<string> lines, string name, Func<string, bool>? activation = null) =>
        lines.All(line => LevelUp.KeywordList(line) is not null || Read(line, name) is not null
            || name.Length > 0 && ReadSelf(line, name) is not null || activation?.Invoke(line) == true);

    internal static bool ReadsLevelBands(LevelUp.Leveler leveler, string name, Func<string, bool>? activation = null) =>
        leveler.Bands.All(band => band.Lines.All(line => LevelUp.KeywordList(line) is not null || Read(line, name) is not null
            || name.Length > 0 && ReadSelf(line, name) is not null || activation?.Invoke(line) == true));

    // The exact anthem and lord printings keep their own recipes (ControllerAnthemRecipe, AlphaAnthemRecipe,
    // AlphaSubtypeLandwalkRecipe); counting them here as
    // well would give their creatures the bonus twice.
    private static bool HasOwnRecipe(CardDefinition definition) =>
        ControllerAnthemRecipe.Knows(definition.Name) && ControllerAnthemRecipe.VerifiedPrice(definition) is not null
        || AlphaAnthemRecipe.IsCandidate(definition.Name, definition.SetCode ?? string.Empty)
        || AlphaSubtypeLandwalkRecipe.IsCandidate(definition.Name, definition.SetCode ?? string.Empty)
        // "All creatures get +1/+0 for each time counter on Infinite Hourglass.": MagicRules adds InfiniteHourglassRecipe.PowerBonus;
        // read here too, every creature got the bonus twice.
        || definition.Name == InfiniteHourglassRecipe.Name;

    internal static IReadOnlyList<Program> ProgramsOf(CardDefinition definition) =>
        (MagicCardTypes.IsPermanent(definition.Types) || Emblems.IsEmblem(definition)) && !HasOwnRecipe(definition) ? Of(definition.OracleText, definition.Name) : [];

    // Programs are filtered by what is asked before any subject is evaluated: a subject "with flying" asks for flying, which
    // must only consult the programs that grant flying.
    private static IEnumerable<Program> Applying(MatchState state, CardInstance recipient, Func<Program, bool> relevant) =>
        ApplyingFrom(state, recipient, relevant).Select(applied => applied.Program);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Program[]> GraveyardCache = new(StringComparer.Ordinal);

    // Programs that function from the graveyard, by definition id (an empty array for almost every card).
    private static Program[] GraveyardProgramsOf(CardDefinition definition) =>
        GraveyardCache.GetOrAdd(definition.Id, _ => !definition.OracleText.Contains(" graveyard", StringComparison.Ordinal) ? []
            : ProgramsOf(definition).Where(program => program.FromGraveyard).ToArray());

    // The battlefield's sources, then the graveyard cards whose statics function there (as their owner's), then the vanguard
    // cards in the command zones (CR 902.7: their static abilities affect the game from there).
    private static IEnumerable<(CardInstance Source, IReadOnlyList<Program> Programs)> Sources(MatchState state)
    {
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            var programs = ProgramsOf(state.Cards.GetDefinition(source.Id));
            if (programs.Count > 0) yield return (source, programs);
        }
        foreach (var player in state.Players)
            foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player.Id)).Order)
                if (state.Cards.TryGet(id) is { } card && GraveyardProgramsOf(state.Cards.GetDefinition(id)) is { Length: > 0 } fromGraveyard)
                    yield return (card, fromGraveyard);
        foreach (var avatar in VanguardStatics.Sources(state))
            yield return avatar;
        // Emblems in the command zones (CR 114): their statics affect their owner's creatures.
        foreach (var player in state.Players)
            foreach (var id in state.Zone(ZoneId.Of(ZoneKind.CommandZone, player.Id)).Order)
                if (state.Cards.TryGet(id) is { } emblem && Emblems.IsEmblem(state.Cards.GetDefinition(id))
                    && ProgramsOf(state.Cards.GetDefinition(id)) is { Count: > 0 } emblemPrograms)
                    yield return (emblem, emblemPrograms);
    }

    private static IEnumerable<(Program Program, CardInstance Source)> ApplyingFrom(MatchState state, CardInstance recipient, Func<Program, bool> relevant)
    {
        foreach (var (source, programs) in Sources(state))
        {
            var inGraveyard = source.Zone.Kind == ZoneKind.Graveyard;
            foreach (var program in programs)
            {
                if (!relevant(program) || program.FromGraveyard != inGraveyard) continue;
                if (program.OnlySelf && (source.Id != recipient.Id || program.Condition?.Invoke(state, source) != true)) continue;
                if (!program.OnlySelf && program.Condition is { } holds && !holds(state, source)) continue;
                if (program.Other && source.Id == recipient.Id) continue;
                // A card in a graveyard is its owner's (CR 108.4a).
                var you = inGraveyard ? source.Owner : source.Controller;
                if (program.Who == Scope.Controller && recipient.Controller != you) continue;
                if (program.Who == Scope.Opponents && recipient.Controller == you) continue;
                if (!program.Subject(state, recipient.Id) && !(program.AlsoSelf && source.Id == recipient.Id)) continue;
                // "of the chosen type": the source's chosen creature type gates the recipients.
                if (program.ChosenTypeSubject
                    && (CreatureTypeChoice.Of(state, source.Id) is not { } chosenType
                        || !MagicRules.HasCurrentSubtype(state, recipient.Id, chosenType))) continue;
                // "of the chosen color": the color chosen as the source entered (AsEntersColorChoice); none chosen, none applies.
                if (program.ChosenColorSubject
                    && (AsEntersColorChoice.ChosenColor(state, source.Id) is not { } chosenColor
                        || !MagicRules.HasCurrentColor(state, recipient.Id, chosenColor.ToString().ToLowerInvariant()))) continue;
                yield return (program, source);
            }
        }
    }

    internal static int StatBonus(MatchState state, CardInstanceId creature, bool toughness)
    {
        if (state.Cards.TryGet(creature) is not { Zone.Kind: ZoneKind.Battlefield } recipient
            || !MagicRules.HasCurrentType(state, creature, MagicCardTypes.Creature)) return 0;
        return ApplyingFrom(state, recipient, program => (toughness ? program.Toughness : program.Power) != 0)
            .Sum(applied => (toughness ? applied.Program.Toughness : applied.Program.Power) * (applied.Program.Times?.Invoke(state, applied.Source) ?? 1));
    }

    internal static bool GrantsKeyword(MatchState state, CardInstance recipient, string keyword) =>
        recipient.Zone.Kind == ZoneKind.Battlefield && LoseSourceKeywordEffect.LastLoss(recipient, keyword) < 0
        && (Applying(state, recipient, program => program.Keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase)).Any()
            || PlanechaseRules.GrantsKeyword(state, recipient, keyword)
            || MagicRules.SchemeGrantsKeyword(state, recipient, keyword));

    /// <summary>The ward costs static group grants give this permanent right now (CR 702.21).</summary>
    internal static IEnumerable<(string Cost, CardInstanceId Source)> WardGrantsFor(MatchState state, CardInstanceId recipient)
    {
        if (state.Cards.TryGet(recipient) is not { Zone.Kind: ZoneKind.Battlefield } card) yield break;
        foreach (var applied in ApplyingFrom(state, card, program => program.WardCost is not null))
            if (applied.Program.WardCost is { } cost) yield return (cost, applied.Source.Id);
    }

    /// <summary>Conditional self-restrictions ("~ gets +2/+2 and can't block as long as ...") on the live card.</summary>
    internal static bool Restricts(MatchState state, CardInstance card, Func<Program, bool> says)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown) return false;
        return ProgramsOf(state.Cards.GetDefinition(card.Id))
            .Any(program => program.OnlySelf && says(program) && (program.Condition?.Invoke(state, card) ?? true));
    }

    internal static IEnumerable<string> KeywordsFor(MatchState state, CardInstance recipient) =>
        recipient.Zone.Kind != ZoneKind.Battlefield ? []
            : Applying(state, recipient, program => program.Keywords.Count > 0).SelectMany(program => program.Keywords)
                .Concat(PlanechaseRules.GrantsKeyword(state, recipient, MagicKeywords.Vigilance) ? [MagicKeywords.Vigilance] : [])
                .Concat(MagicRules.SchemeKeywordsFor(state, recipient))
                .Where(keyword => LoseSourceKeywordEffect.LastLoss(recipient, keyword) < 0).Distinct(StringComparer.OrdinalIgnoreCase);
}
