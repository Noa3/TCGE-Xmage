// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Soulbond (CR 702.96): when a soulbond creature or another creature enters, its controller may pair it with
/// an unpaired creature. Paired creatures stay paired while both are controlled by that player. The pairing
/// choice is an entry decision (the AsEnters* pattern); the link is a pair of tags naming each other.
/// "As long as ~ is paired ..." keyword/stat grants are read live from both partners' definitions.
/// </summary>
internal static partial class Soulbond
{
    internal const string Prefix = "magic.pairing:";
    internal const string TagPrefix = "magic.paired-with:";

    /// <summary>The keywords and stat bonus one soulbond source grants while paired ("both creatures have ...").</summary>
    internal sealed record Grant(IReadOnlyList<string> Keywords, int Power, int Toughness);

    internal static bool HasSoulbond(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim().StartsWith("Soulbond", StringComparison.Ordinal))
        // This catalogue prints Flowering Lumberknot with only its restriction line; it bears soulbond all the same.
        || RestrictsAttackOrBlock(definition);

    internal static bool IsSoulbondKeywordLine(string line) =>
        line.Trim() is var trimmed && (trimmed == "Soulbond" || trimmed.StartsWith("Soulbond (", StringComparison.Ordinal));

    [GeneratedRegex(@"\AAs long as (?<who>.+?) is paired with another creature, (?<rest>.+?)(?:\.\z|\. \([^()]*\)\z|(?<=\."")\z)", RegexOptions.CultureInvariant)]
    private static partial Regex PairedLine();

    /// <summary>Static descriptor marking a soulbond permanent; the grants themselves are read live from the definitions.</summary>
    internal sealed class SoulbondEffect : IEffect
    {
        public string Id => "soulbond";
        public string Describe() => "Soulbond";
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        (GrantOf(definition) is not null || RestrictsAttackOrBlock(definition))
        && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && MagicCardPool.StaticEffectsOf(definition) is [SoulbondEffect];

    [GeneratedRegex(@"\Aeach of those creatures gets (?<p>[+-]\d+)/(?<t>[+-]\d+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex EachGets();

    /// <summary>The implemented paired grant of a definition (keywords and/or stats), or null when it has none or only a quoted ability.</summary>
    internal static Grant? GrantOf(CardDefinition definition) => GrantOf(definition.Name, definition.OracleText);

    internal static Grant? GrantOf(string name, string oracleText)
    {
        Grant? found = null;
        foreach (var rawField in oracleText.Split('$'))
        {
            var field = rawField.Trim();
            if (PairedLine().Match(field) is not { Success: true } match) continue;
            var who = match.Groups["who"].Value;
            if (who != name && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
            var rest = match.Groups["rest"].Value;
            if (EachGets().Match(rest) is { Success: true } gets)
            {
                var grant = new Grant([], int.Parse(gets.Groups["p"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture),
                    int.Parse(gets.Groups["t"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture));
                found = found is null ? grant : new Grant([.. found.Keywords, .. grant.Keywords], found.Power + grant.Power, found.Toughness + grant.Toughness);
                continue;
            }
            if (rest.StartsWith("both creatures have ", StringComparison.Ordinal))
            {
                var remainder = rest["both creatures have ".Length..];
                var sentence = remainder.Contains('.') ? remainder[..remainder.IndexOf('.')] : remainder;
                var keywords = sentence.StartsWith("protection from ", StringComparison.Ordinal)
                    ? ProtectionQuality.KeywordsOfLine(sentence)
                    : KeywordGrants.Parse(sentence);
                if (keywords is null) return null;
                var grant = new Grant(keywords, 0, 0);
                found = found is null ? grant : new Grant([.. found.Keywords, .. grant.Keywords], found.Power, found.Toughness);
                continue;
            }
            // "each of those creatures has \"<activated ability>\"" (Deadeye Navigator): offered on both paired creatures by
            // GrantedAbilities.For; only an activated ability the shared reader reads whole.
            if (QuotedGrant(rest) is { } quoted && GrantedAbilities.AnyActivated(quoted) is { IsManaAbility: false })
            {
                found ??= new Grant([], 0, 0);
                continue;
            }
            return null;
        }
        return found;
    }

    [GeneratedRegex(@"\Aeach of those creatures has ""(?<ability>[^""]+)""\z", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedRest();

    internal static string? QuotedGrant(string rest) => QuotedRest().Match(rest.Trim()) is { Success: true } match ? match.Groups["ability"].Value : null;

    /// <summary>The quoted activated ability a paired line of this field grants, or null.</summary>
    internal static string? QuotedGrantOfField(string name, string field) =>
        PairedLine().Match(field.Trim()) is { Success: true } match
        && (match.Groups["who"].Value == name || name.Contains(',') && match.Groups["who"].Value == name[..name.IndexOf(',')])
            ? QuotedGrant(match.Groups["rest"].Value) : null;

    internal static bool IsImplementedGrantLine(CardDefinition definition, string line) =>
        PairedLine().IsMatch(line.Trim()) && GrantOf(definition) is not null;

    internal static bool IsImplementedGrantLine(string name, string oracleText, string line) =>
        PairedLine().IsMatch(line.Trim()) && GrantOf(name, oracleText) is not null;

    internal static bool IsRestrictionLine(string line) =>
        line.Contains("can't attack or block unless it's paired with a creature with soulbond", StringComparison.Ordinal);

    /// <summary>"~ can't attack or block unless it's paired with a creature with soulbond." (Flowering Lumberknot).</summary>
    internal static bool RestrictsAttackOrBlock(CardDefinition definition) =>
        definition.OracleText.Contains("can't attack or block unless it's paired with a creature with soulbond", StringComparison.Ordinal);

    internal static CardInstanceId? PartnerOf(MatchState state, CardInstance card)
    {
        foreach (var tag in card.Tags)
            if (tag.StartsWith(TagPrefix, StringComparison.Ordinal)
                && long.TryParse(tag[TagPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                && state.Cards.TryGet(new CardInstanceId(id)) is { Zone.Kind: ZoneKind.Battlefield } partner
                && partner.Controller == card.Controller)
                return partner.Id;
        return null;
    }

    internal static bool IsPaired(MatchState state, CardInstance card) => PartnerOf(state, card) is not null;

    internal static bool PairedWithSoulbond(MatchState state, CardInstance card) =>
        PartnerOf(state, card) is { } partner && HasSoulbond(state.Cards.GetDefinition(partner));

    internal static void Pair(MatchState state, CardInstanceId first, CardInstanceId second)
    {
        state.Cards.Get(first).Tags.Add(TagPrefix + second.Value.ToString(CultureInfo.InvariantCulture));
        state.Cards.Get(second).Tags.Add(TagPrefix + first.Value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Breaks every pairing involving a permanent that left the battlefield.</summary>
    internal static void Unpair(MatchState state, CardInstanceId departed)
    {
        var tag = TagPrefix + departed.Value.ToString(CultureInfo.InvariantCulture);
        foreach (var card in state.Cards.All())
        {
            card.Tags.Remove(tag);
            if (card.Id == departed) card.Tags.RemoveWhere(existing => existing.StartsWith(TagPrefix, StringComparison.Ordinal));
        }
    }

    private static IEnumerable<Grant> GrantsInvolved(MatchState state, CardInstance card)
    {
        if (PartnerOf(state, card) is not { } partner) yield break;
        if (GrantOf(state.Cards.GetDefinition(card.Id)) is { } own) yield return own;
        if (GrantOf(state.Cards.GetDefinition(partner)) is { } theirs) yield return theirs;
    }

    internal static bool GrantsKeyword(MatchState state, CardInstance card, string keyword) =>
        !card.IsFaceDown && MagicRules.HasPrintedAbilities(card)
        && GrantsInvolved(state, card).Any(grant => grant.Keywords.Contains(keyword, StringComparer.Ordinal));

    internal static IEnumerable<string> KeywordsFor(MatchState state, CardInstance card) =>
        card.IsFaceDown ? [] : GrantsInvolved(state, card).SelectMany(grant => grant.Keywords);

    internal static int StatBonusFor(MatchState state, CardInstanceId id, bool toughness) =>
        state.Cards.TryGet(id) is { } card
            ? GrantsInvolved(state, card).Sum(grant => toughness ? grant.Toughness : grant.Power) : 0;

    internal static IEnumerable<string> ProtectionGrants(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { } card
            ? GrantsInvolved(state, card).SelectMany(grant => grant.Keywords)
                .Where(keyword => keyword.StartsWith(MagicKeywords.Protection + ":", StringComparison.Ordinal)) : [];

    // The entry pairing choice ("you may pair ... when either enters").

    private static string KeyFor(CardInstanceId entering) => Prefix + entering.Value.ToString(CultureInfo.InvariantCulture);

    private static List<CardInstanceId> Candidates(MatchState state, CardInstance entering, bool enteringSoulbond)
    {
        var result = new List<CardInstanceId>();
        foreach (var candidate in state.Battlefields)
        {
            if (candidate.Id == entering.Id || candidate.Controller != entering.Controller || candidate.IsFaceDown) continue;
            if (!MagicRules.HasCurrentType(state, candidate.Id, MagicCardTypes.Creature)) continue;
            if (PartnerOf(state, candidate) is not null) continue;
            if (!enteringSoulbond && !HasSoulbond(state.Cards.GetDefinition(candidate.Id))) continue;
            result.Add(candidate.Id);
        }
        result.Sort((left, right) => left.Value.CompareTo(right.Value));
        return result;
    }

    private static string PromptFor(MatchState state, CardInstance entering, bool enteringSoulbond) =>
        enteringSoulbond
            ? $"{state.Cards.GetDefinition(entering.Id).Name} is entering: you may pair it with a creature you control."
            : "A creature you control is entering: you may pair it with a soulbond creature you control.";

    private static DecisionOption[] Options(MatchState state, CardInstance entering, bool enteringSoulbond) =>
    [
        .. Candidates(state, entering, enteringSoulbond)
            .Select(candidate => new DecisionOption($"card:{candidate.Value}", state.Cards.GetDefinition(candidate).Name, candidate)),
        new DecisionOption(DecisionOptions.Decline, "Do not pair", entering.Id),
    ];

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false } card) return;
        if (!MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)) return;
        if (state.TryGetPlayer(card.Controller, out var controller) && controller.HasLost) return;
        var enteringSoulbond = HasSoulbond(state.Cards.GetDefinition(id));
        if (Options(state, card, enteringSoulbond) is not { Length: > 1 } options) return;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
            PromptFor(state, card, enteringSoulbond), options, minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
    }

    private static CardInstance? EnteringFor(MatchState state, DecisionRequest request, out bool enteringSoulbond)
    {
        enteringSoulbond = false;
        if (!IsQuestion(request)
            || !long.TryParse(request.AbilityId![Prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || state.Cards.TryGet(new CardInstanceId(id)) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield } entering
            || entering.Controller != request.Player || PartnerOf(state, entering) is not null)
            return null;
        enteringSoulbond = HasSoulbond(state.Cards.GetDefinition(entering.Id));
        return entering;
    }

    /// <summary>
    /// The question is judged by its own shape, not by comparing its list with the table: creatures that arrive together
    /// (a mass blink) are asked about one after another, and each answer or later arrival changes who is unpaired. A list
    /// that had to stay equal refused every answer, "Do not pair" included, and the match stood still.
    /// </summary>
    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (!IsQuestion(request) || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Count < 2 || request.Options[^1].Id != DecisionOptions.Decline
            || request.Options.Take(request.Options.Count - 1).Any(option => CandidateOf(option.Id) is null))
            return DecisionValidation.Fail("That pairing choice is no longer available.");
        return DecisionValidation.Ok;
    }

    private static CardInstanceId? CandidateOf(string optionId) =>
        optionId.StartsWith("card:", StringComparison.Ordinal)
        && long.TryParse(optionId["card:".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? new CardInstanceId(id) : null;

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        // CR 702.95c: a creature that left, changed sides or was paired in the meantime pairs with nobody.
        if (CandidateOf(answer.SelectedOptionIds[0]) is { } partner && EnteringFor(state, request, out var enteringSoulbond) is { } entering
            && Candidates(state, entering, enteringSoulbond).Contains(partner))
        {
            Pair(state, entering.Id, partner);
            runtime.Log($"{request.Player} pairs {state.Cards.GetDefinition(entering.Id).Name} with {state.Cards.GetDefinition(partner).Name}.");
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
