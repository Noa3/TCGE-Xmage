// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ becomes a 2/1 blue Faerie creature with flying until end of turn. It's still a land." (manlands, keyrunes,
/// monuments): until end of turn the permanent is also a creature (layer 4) with those creature types and, when printed,
/// the artifact type, has that color (layer 5) and that base power and toughness (layer 7b), and gains the keywords
/// (layer 6). The animation is one <see cref="TurnBoundEffect"/> on the permanent whose kind carries the printed values,
/// so snapshots, replay and restore keep it; MagicRules' type, color and base-stat queries read it.
/// </summary>
internal static partial class SelfAnimation
{
    internal const string Prefix = "magic.animated:";
    internal const string NoAbilitiesKind = "magic.no-abilities";

    internal sealed record Animation(int Power, int Toughness, IReadOnlyList<string> Colors, IReadOnlyList<string> Subtypes,
        bool Artifact, IReadOnlyList<string> Keywords)
    {
        /// <summary>No \"until end of turn\": the permanent stays animated until it leaves the battlefield (CR 611.2a).</summary>
        internal bool Lasting { get; init; }

        internal bool Unblockable { get; init; }

        /// <summary>"loses all abilities": layer 6 removal riding the animation (Turn to Frog, Humble, ...).</summary>
        internal bool LosesAllAbilities { get; init; }

        /// <summary>The ward cost granted while animated ("{3}" of "with ward {3}", Hall of Storm Giants), or null.</summary>
        internal string? WardCost { get; init; }

        /// <summary>The quoted granted trigger text while animated (Den of the Bugbear, Hive of the Eye Tyrant), or null.</summary>
        internal string? TriggerText { get; init; }

        /// <summary>Base power and toughness each equal the number of lands the controller controls (Druid Class level 3).</summary>
        internal bool DynamicLandsCount { get; init; }

        internal string Kind => Prefix + string.Join("|", Power.ToString(CultureInfo.InvariantCulture), Toughness.ToString(CultureInfo.InvariantCulture),
            string.Join(",", Colors), string.Join(",", Subtypes), Artifact ? "artifact" : "-")
            + (WardCost is null && TriggerText is null && !DynamicLandsCount ? "" : $"|{WardCost ?? "-"}|{TriggerText ?? "-"}")
            + (DynamicLandsCount ? "|lands" : "");

        internal IReadOnlyList<string> Apply(IReadOnlyList<string> types)
        {
            var result = types.ToList();
            if (LosesAllAbilities && Subtypes.Count > 0)
            {
                // A new creature type replaces the old creature subtypes while other card types stay.
                var keptTypes = new List<string>();
                foreach (var type in result)
                {
                    var words = type.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Where(word => !CreatureTypes.All.Contains(word, StringComparer.OrdinalIgnoreCase)).ToArray();
                    if (words.Length > 0) keptTypes.Add(string.Join(' ', words));
                }
                result = keptTypes;
            }
            if (Artifact && !result.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase)) result.Insert(0, MagicCardTypes.Artifact);
            if (!result.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))
                result.Insert(result.FindIndex(type => type.Equals(MagicCardTypes.Artifact, StringComparison.OrdinalIgnoreCase)) + 1, MagicCardTypes.Creature);
            foreach (var subtype in Subtypes)
                if (!result.Contains(subtype, StringComparer.OrdinalIgnoreCase)) result.Add(subtype);
            return result;
        }
    }

    [GeneratedRegex(@"\A(?:Until end of turn, )?(?<who>.+?) becomes an? (?:(?<p>\d{1,2})/(?<t>\d{1,2}) )?(?<words>(?:[A-Za-z-]+ )*?)(?<artifact>artifact )?creature(?: with (?<kw>[^.""]+?))?(?<unblockable> and (?:is unblockable|can't be blocked))?(?<eot> until end of turn)?(?<unblockable2> and can't be blocked this turn)?(?:\. It's still a land| that's still a land)?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    // "This creature's power and toughness are each equal to the number of lands you control." (Druid Class).
    internal const string LandsCountText = "This creature's power and toughness are each equal to the number of lands you control.";

    private static readonly Dictionary<string, string> ColorWords = new(StringComparer.Ordinal)
    {
        ["white"] = "White", ["blue"] = "Blue", ["black"] = "Black", ["red"] = "Red", ["green"] = "Green",
    };

    /// <summary>The self-animation an activation body prints, or null for any other text.</summary>
    internal static Animation? Read(string body, string name)
    {
        var text = ExactActivationBody.WithoutReminder(body.Trim());
        // "X can't be 0." (Lair of the Hydra): a choice restriction on the announced X, not part of
        // the animation sentence (the X itself arrives substituted by XCostActivation's samples).
        text = Regex.Replace(text, @"\s*(?:X|\d+) can't be 0\.\z", "");
        // A quoted granted trigger after "with" (Den of the Bugbear, Hive of the Eye Tyrant): the
        // quotation is the trigger text the animated permanent gains; the head before it animates.
        string? triggerText = null;
        var quoteStart = text.IndexOf('"');
        if (quoteStart >= 0)
        {
            var quoteEnd = text.IndexOf('"', quoteStart + 1);
            if (quoteEnd < 0) return null;
            triggerText = text[(quoteStart + 1)..quoteEnd].Trim();
            var tail = text[(quoteEnd + 1)..].Trim();
            if (tail is not ("" or "It's still a land." or "that's still a land.")) return null;
            var head = text[..quoteStart].TrimEnd();
            if (head.EndsWith(" and", StringComparison.Ordinal)) head = head[..^4].TrimEnd();
            if (head.EndsWith(" with", StringComparison.Ordinal)) head = head[..^5].TrimEnd();
            text = head.EndsWith('.') ? head : head + ".";
        }
        Animation? Fallback() => triggerText is null ? ReadExtended(text, name) : null;
        if (Sentence().Match(text) is not { Success: true } match) return Fallback();
        var who = match.Groups["who"].Value;
        if (who != name && who is not ("this land" or "this artifact" or "this creature" or "this permanent" or "this Vehicle")
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return Fallback();
        var untilEndOfTurn = match.Groups["eot"].Success || text.StartsWith("Until end of turn, ", StringComparison.Ordinal);
        var colors = new List<string>();
        var subtypes = new List<string>();
        foreach (var word in match.Groups["words"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word == "and" || word == "colorless") continue;
            if (ColorWords.TryGetValue(word, out var color)) colors.Add(color);
            else if (char.IsUpper(word[0]) && CreatureTypes.All.Contains(word, StringComparer.Ordinal)) subtypes.Add(word);
            // "white and black elemental creature" (Shambling Vent's printing): a lower-cased creature type.
            else if (char.IsLower(word[0]) && CreatureTypes.All.Contains(char.ToUpperInvariant(word[0]) + word[1..], StringComparer.Ordinal))
                subtypes.Add(char.ToUpperInvariant(word[0]) + word[1..]);
            else return Fallback();
        }
        IReadOnlyList<string> keywords = [];
        // "and is unblockable" / "and can't be blocked": only for the same until-end-of-turn duration.
        var unblockable = match.Groups["unblockable"].Success || match.Groups["unblockable2"].Success;
        if (unblockable && !untilEndOfTurn) return Fallback();
        string? wardCost = null;
        if (match.Groups["kw"].Success)
        {
            var kw = match.Groups["kw"].Value;
            // "ward {3}" (Hall of Storm Giants): a ward trigger grant, not a passive keyword.
            if (Regex.Match(kw, @"(?:^|, | and )ward (?<cost>\{[0-9WUBRG]+\})") is { Success: true } ward)
            {
                wardCost = ward.Groups["cost"].Value;
                kw = Regex.Replace(kw, @"(?:^|, | and )?ward \{[0-9WUBRG]+\}", "").Trim(' ', ',');
                kw = Regex.Replace(Regex.Replace(kw, @"\Aand\s+", ""), @"\s+and\z", "").Trim(' ', ',');
            }
            if (kw.Length > 0 && (keywords = KeywordGrants.Parse(kw) ?? []).Count == 0) return Fallback();
        }
        var dynamicLands = triggerText == LandsCountText;
        if (dynamicLands) triggerText = null;
        if (!match.Groups["p"].Success && !dynamicLands) return Fallback();
        if (triggerText is not null
            && ExactTriggerFallback.Read(new XmageCard { Name = name }, triggerText, 0) is null)
            return Fallback();
        var power = match.Groups["p"].Success ? int.Parse(match.Groups["p"].Value, CultureInfo.InvariantCulture) : 0;
        var toughness = match.Groups["t"].Success ? int.Parse(match.Groups["t"].Value, CultureInfo.InvariantCulture) : 0;
        return new Animation(power, toughness,
            colors, subtypes, match.Groups["artifact"].Success, keywords)
        { Lasting = !untilEndOfTurn, Unblockable = unblockable, WardCost = wardCost, TriggerText = triggerText, DynamicLandsCount = dynamicLands };
    }

    // Newer wording and the compact forms: "becomes a Dragon with base power and toughness 4/4",
    // "becomes a blue Serpent with base power and toughness 4/4", "becomes a 3/3 Frog until end of turn",
    // "becomes a Dinosaur artifact creature with base power and toughness 4/3 in addition to its other types".
    private static Animation? ReadExtended(string text, string name)
    {
        var raw = text.Trim();
        if (!raw.EndsWith('.')) return null;
        raw = raw[..^1];
        var untilEndOfTurn = false;
        if (raw.StartsWith("Until end of turn, ", StringComparison.OrdinalIgnoreCase))
        {
            untilEndOfTurn = true;
            raw = raw["Until end of turn, ".Length..];
        }
        for (var changed = true; changed;)
        {
            changed = false;
            if (raw.EndsWith(" until end of turn", StringComparison.OrdinalIgnoreCase))
            {
                untilEndOfTurn = true;
                raw = raw[..^" until end of turn".Length].TrimEnd();
                changed = true;
            }
            foreach (var tail in new[] { ". It's still a land", " that's still a land", " in addition to its other types" })
                if (raw.EndsWith(tail, StringComparison.OrdinalIgnoreCase))
                {
                    raw = raw[..^tail.Length].TrimEnd();
                    changed = true;
                }
            if (Regex.Match(raw, @"(?:\.\s*It's still (?:a|an) [A-Za-z ]+| that's still (?:a|an) [A-Za-z ]+)\z", RegexOptions.IgnoreCase) is { Success: true } still)
            {
                raw = raw[..still.Index].TrimEnd();
                changed = true;
            }
        }
        var at = raw.IndexOf(" becomes ", StringComparison.OrdinalIgnoreCase);
        if (at <= 0) return null;
        var who = raw[..at].Trim();
        if (who != name && who is not ("this land" or "this artifact" or "this creature" or "this permanent" or "this Vehicle")
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        var body = raw[(at + " becomes ".Length)..].Trim();
        if (body.Contains("loses all abilities", StringComparison.OrdinalIgnoreCase)) return null;
        var unblockable = false;
        foreach (var phrase in new[] { " and is unblockable", " and can't be blocked this turn", " and can't be blocked" })
            if (body.EndsWith(phrase, StringComparison.OrdinalIgnoreCase))
            {
                unblockable = true;
                body = body[..^phrase.Length].TrimEnd();
                break;
            }
        if (unblockable && !untilEndOfTurn) return null;
        int? basePower = null, baseToughness = null;
        string? keywordText = null;
        var withAt = body.IndexOf(" with ", StringComparison.OrdinalIgnoreCase);
        if (withAt >= 0)
        {
            var left = body[..withAt].Trim();
            var right = body[(withAt + " with ".Length)..].Trim();
            var baseMatch = Regex.Match(right, @"\Abase power and toughness (?<p>\d{1,2})/(?<t>\d{1,2})\b", RegexOptions.IgnoreCase);
            if (baseMatch.Success)
            {
                basePower = int.Parse(baseMatch.Groups["p"].Value, CultureInfo.InvariantCulture);
                baseToughness = int.Parse(baseMatch.Groups["t"].Value, CultureInfo.InvariantCulture);
                var rest = right[baseMatch.Length..].Trim();
                rest = Regex.Replace(rest, @"^(?:,?\s*and\b|,)\s*", "", RegexOptions.IgnoreCase);
                if (rest.StartsWith("gains ", StringComparison.OrdinalIgnoreCase)) rest = rest["gains ".Length..].Trim();
                if (rest.Length > 0) keywordText = rest;
            }
            else keywordText = right;
            body = left;
        }
        // "..., flying, and haste": a keyword list after the type words and base power phrase.
        var commaAt = body.IndexOf(',');
        if (commaAt > 0)
        {
            var right = body[(commaAt + 1)..].Trim();
            right = Regex.Replace(right, @"^(?:and\s+)?", "");
            keywordText = keywordText is null ? right : keywordText + ", " + right;
            body = body[..commaAt].Trim();
        }
        // "becomes a Dragon ... and gains flying"
        var gainsAt = body.IndexOf(" and gains ", StringComparison.OrdinalIgnoreCase);
        if (gainsAt > 0)
        {
            var right = body[(gainsAt + " and gains ".Length)..].Trim();
            keywordText = keywordText is null ? right : keywordText + ", " + right;
            body = body[..gainsAt].Trim();
        }
        if (basePower is null)
        {
            var baseMatch = Regex.Match(body, @"(?:^|\s)base power and toughness (?<p>\d{1,2})/(?<t>\d{1,2})\b", RegexOptions.IgnoreCase);
            if (baseMatch.Success)
            {
                basePower = int.Parse(baseMatch.Groups["p"].Value, CultureInfo.InvariantCulture);
                baseToughness = int.Parse(baseMatch.Groups["t"].Value, CultureInfo.InvariantCulture);
                body = (body[..baseMatch.Index] + body[(baseMatch.Index + baseMatch.Length)..]).Trim();
                body = Regex.Replace(body, @"\bwith\s*$", "").Trim();
            }
        }
        body = Regex.Replace(body, @"\A(?:a|an) ", "", RegexOptions.IgnoreCase).Trim();
        int? leadingPower = null, leadingToughness = null;
        var leading = Regex.Match(body, @"^(?<p>\d{1,2})/(?<t>\d{1,2})(?:\s+|$)");
        if (leading.Success)
        {
            leadingPower = int.Parse(leading.Groups["p"].Value, CultureInfo.InvariantCulture);
            leadingToughness = int.Parse(leading.Groups["t"].Value, CultureInfo.InvariantCulture);
            body = body[leading.Length..].Trim();
        }
        var power = leadingPower ?? basePower;
        var toughness = leadingToughness ?? baseToughness;
        if (power is null || toughness is null) return null;
        var colors = new List<string>();
        var subtypes = new List<string>();
        var artifact = false;
        var hasTypeShape = false;
        foreach (var word in body.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word is "and" or "colorless") continue;
            if (word.Equals("artifact", StringComparison.OrdinalIgnoreCase)) { artifact = true; hasTypeShape = true; continue; }
            if (word.Equals("creature", StringComparison.OrdinalIgnoreCase)) { hasTypeShape = true; continue; }
            if (ColorWords.TryGetValue(word.ToLowerInvariant(), out var color)) { colors.Add(color); continue; }
            if (char.IsUpper(word[0]) && CreatureTypes.All.Contains(word, StringComparer.Ordinal)) { subtypes.Add(word); hasTypeShape = true; continue; }
            if (char.IsLower(word[0]) && CreatureTypes.All.Contains(char.ToUpperInvariant(word[0]) + word[1..], StringComparer.Ordinal))
            {
                subtypes.Add(char.ToUpperInvariant(word[0]) + word[1..]);
                hasTypeShape = true;
                continue;
            }
            return null;
        }
        if (!hasTypeShape) return null;
        IReadOnlyList<string> keywords = [];
        string? wardCost = null;
        var allCreatureTypes = false;
        if (!string.IsNullOrWhiteSpace(keywordText))
        {
            var kw = keywordText;
            if (Regex.Match(kw, @"(?:^|, | and )ward (?<cost>\{[0-9WUBRG]+\})") is { Success: true } ward)
            {
                wardCost = ward.Groups["cost"].Value;
                kw = Regex.Replace(kw, @"(?:^|, | and )?ward \{[0-9WUBRG]+\}", "").Trim(' ', ',');
                kw = Regex.Replace(kw, @"\Aand\s+", "").Trim(' ', ',');
            }
            if (Regex.IsMatch(kw, @"\ball creature types\b", RegexOptions.IgnoreCase))
            {
                allCreatureTypes = true;
                kw = Regex.Replace(kw, @"(?:,?\s*and\s+)?\bgains?\s+all creature types\b", "", RegexOptions.IgnoreCase);
                kw = Regex.Replace(kw, @"(?:,?\s*and\s+)?\ball creature types\b", "", RegexOptions.IgnoreCase);
                kw = Regex.Replace(kw, @"\bgains?\s+", "", RegexOptions.IgnoreCase).Trim(' ', ',');
                kw = Regex.Replace(kw, @"\Aand\s+", "").Trim(' ', ',');
            }
            if (kw.Length > 0 && (keywords = KeywordGrants.Parse(kw) ?? []).Count == 0) return null;
        }
        if (allCreatureTypes) keywords = [.. keywords, MagicKeywords.Changeling];
        return new Animation(power.Value, toughness.Value, colors, subtypes, artifact, keywords)
        {
            Lasting = !untilEndOfTurn, Unblockable = unblockable, WardCost = wardCost,
        };
    }

    internal static void ApplyTo(CardInstance source, MatchState state, Animation animation)
    {
        int? expires = animation.Lasting ? null : state.TurnNumber;
        source.TurnBound.RemoveAll(effect => effect.Kind == NoAbilitiesKind);
        source.TurnBound.Add(new TurnBoundEffect(animation.Kind, null, expires));
        if (animation.LosesAllAbilities)
            source.TurnBound.Add(new TurnBoundEffect(NoAbilitiesKind, null, expires));
        foreach (var keyword in animation.Keywords)
            source.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(keyword), keyword, expires));
        if (animation.Unblockable) source.TurnBound.Add(new TurnBoundEffect(CannotBeBlockedThisTurnEffect.Kind, null, state.TurnNumber));
    }

    /// <summary>Whether the permanent currently has an unconsumed "loses all abilities" animation marker.</summary>
    internal static bool HasNoAbilities(CardInstance card) => card.HasTurnBound(NoAbilitiesKind);

    /// <summary>The keyword grants a layer-6 removal left in place: animation keywords and later grants (CR 613.7).</summary>
    internal static IReadOnlyList<string> KeywordsAfterNoAbilities(CardInstance card)
    {
        var marker = card.TurnBound.FindLastIndex(effect => effect.Kind == NoAbilitiesKind);
        return marker < 0 ? [] : card.TurnBound.Skip(marker + 1)
            .Where(effect => effect.Keyword is not null).Select(effect => effect.Keyword!).ToArray();
    }

    internal static bool GrantedAfterNoAbilities(CardInstance card, string keyword) =>
        card.HasTurnBound(NoAbilitiesKind)
        && KeywordsAfterNoAbilities(card).Contains(keyword, StringComparer.OrdinalIgnoreCase);

    /// <summary>The animation in force on this permanent this turn, or null.</summary>
    internal static Animation? Of(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.TurnBound.Count == 0) return null;
        for (var i = card.TurnBound.Count - 1; i >= 0; i--)
        {
            var effect = card.TurnBound[i];
            if (effect.ExpiresOnTurn is { } turn && turn != state.TurnNumber || !effect.Kind.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            var parts = effect.Kind[Prefix.Length..].Split('|');
            if (parts.Length is not (5 or 7 or 8)) continue;
            return new Animation(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture),
                parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries), parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries),
                parts[4] == "artifact", [])
            {
                WardCost = parts.Length > 5 && parts[5] != "-" ? parts[5] : null,
                TriggerText = parts.Length > 6 && parts[6] != "-" ? parts[6] : null,
                DynamicLandsCount = parts.Length > 7 && parts[7] == "lands",
                LosesAllAbilities = card.TurnBound.Any(effect => effect.Kind == NoAbilitiesKind
                    && (effect.ExpiresOnTurn is null || effect.ExpiresOnTurn == state.TurnNumber)),
            };
        }
        return null;
    }

    internal static bool IsKind(string kind) => kind.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>
    /// A trigger granted by an animation (Hall of Storm Giants' ward, Den of the Bugbear's and Hive
    /// of the Eye Tyrant's quoted attack triggers): the printed text carries it inside the activation
    /// line, so the shape checks run against a synthetic definition holding just that text.
    /// </summary>
    internal static bool SupportsGranted(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability.Name == "Ward" && ability.Text.StartsWith("Ward {", StringComparison.Ordinal))
            return Ward.Supports(new CardDefinition { Id = definition.Id, Name = definition.Name, OracleText = ability.Text }, ability)
                && definition.OracleText.Contains(ability.Text[5..], StringComparison.OrdinalIgnoreCase);
        return definition.OracleText.Contains($"\"{ability.Text}\"", StringComparison.Ordinal)
            && (ExactSelfAttackTrigger.Supports(definition, ability) || TargetedTriggerBody.Supports(definition, ability));
    }
}

/// <summary>The source (or, for "target land becomes ...", the first target) becomes the printed creature (SelfAnimation).</summary>
internal sealed class AnimateSelfEffect(SelfAnimation.Animation animation, bool target = false) : EffectComponent
{
    internal SelfAnimation.Animation Animation { get; } = animation;
    internal bool Target { get; } = target;

    public override string Id => (Target ? "animate-target:" : "animate-self:") + Animation.Kind + ":" + string.Join(",", Animation.Keywords) + (Animation.Lasting ? ":lasting" : "") + (Animation.Unblockable ? ":unblockable" : "");

    public override string Describe() => $"{(Target ? "target permanent" : "this permanent")} becomes a {Animation.Power}/{Animation.Toughness} creature{(Animation.LosesAllAbilities ? " and loses all abilities" : "")}{(Animation.Lasting ? "" : " until end of turn")}";

    public override void Resolve(EffectContext context)
    {
        if ((Target ? context.TargetOrNull(0) : context.State.Cards.TryGet(context.Resolution.Source)) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        SelfAnimation.ApplyTo(source, context.State, Animation);
        context.Log($"{context.State.Cards.GetDefinition(source.Id).Name} becomes a {Animation.Power}/{Animation.Toughness} creature until end of turn.");
    }
}

/// <summary>"Until end of turn, lands you control become 2/2 creatures that are still lands." (Rude Awakening):
/// every land the controller controls as the instruction resolves is animated for the turn; lands that
/// arrive later are not affected.</summary>
internal sealed class AnimateLandsYouControlEffect(SelfAnimation.Animation animation) : EffectComponent
{
    internal SelfAnimation.Animation Animation { get; } = animation;
    public override string Id => "animate-lands-you-control:" + Animation.Kind;
    public override string Describe() => $"lands you control become {Animation.Power}/{Animation.Toughness} creatures until end of turn";

    public override void Resolve(EffectContext context)
    {
        var lands = context.State.Battlefields
            .Where(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Land))
            .ToArray();
        foreach (var land in lands) SelfAnimation.ApplyTo(land, context.State, Animation);
        context.Log($"{lands.Length} land(s) become {Animation.Power}/{Animation.Toughness} creatures until end of turn.");
    }
}
