// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast this spell, return a creature you control to its owner's
/// hand." (Familiar's Ruse, Deprive, Disappearing Act, Fear of Isolation, Devour in Flames): a
/// mandatory additional cost announced with the cast - the returned permanents as chosen cost
/// cards, moved to their owner's hand when the cost is paid (MagicRules.PayCastingCardCosts).
/// The plain cast is refused in ValidatePlayCard. Infernal Harvest's "return X Swamps" (the
/// announced X is the count) stays unread.
/// </summary>
internal static partial class CastReturn
{
    internal const string ReturnMode = "magic.cast-return";

    internal enum SubjectKind { Creature, Land, Permanent, Island, Plains, Swamp, Mountain, Forest }

    internal sealed record Info(int Count, SubjectKind Subject, bool Alternative = false);

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), return (?:(?<count>a|an|two|three) )?(?<subj>.+?) to its owner's hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReturnFirst();

    // "You may return three Islands you control to their owner's hand rather than pay Thwart's mana cost."
    [GeneratedRegex(@"\AYou may return (?:(?<count>a|an|two|three) )?(?<subj>.+?) to (?:its|their) owner's hand rather than pay (?<who>.+?)'s mana cost\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReturnAlternative();

    private static SubjectKind? SubjectOf(string subject) => subject switch
    {
        "creature you control" or "creatures you control" => SubjectKind.Creature,
        "land you control" or "lands you control" => SubjectKind.Land,
        "permanent you control" or "permanents you control" => SubjectKind.Permanent,
        "Island you control" or "Islands you control" => SubjectKind.Island,
        "Plains you control" => SubjectKind.Plains,
        "Swamp you control" or "Swamps you control" => SubjectKind.Swamp,
        "Mountain you control" or "Mountains you control" => SubjectKind.Mountain,
        "Forest you control" or "Forests you control" => SubjectKind.Forest,
        _ => null,
    };

    private static bool WhoMatches(Match match, CardDefinition definition)
    {
        var who = match.Groups["who"].Value;
        return who == "this spell" || who == definition.Name;
    }

    private static int CountOf(Match match) => match.Groups["count"].Value switch
    {
        "two" => 2, "three" => 3, _ => 1,
    };

    // The subject's first word carries the number ("a creature ...", "three Islands ...").
    private static bool IsPluralSubject(string subject) =>
        subject.Split(' ', 2)[0].EndsWith("s", StringComparison.Ordinal);

    internal static Info? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            var trimmed = field.Trim();
            if (ReturnFirst().Match(trimmed) is { Success: true } match && WhoMatches(match, definition))
            {
                if (SubjectOf(match.Groups["subj"].Value) is not { } subject) return null;
                var count = CountOf(match);
                if ((count > 1) != IsPluralSubject(match.Groups["subj"].Value)) return null;
                return new Info(count, subject);
            }
            if (ReturnAlternative().Match(trimmed) is { Success: true } alt && alt.Groups["who"].Value == definition.Name)
            {
                if (SubjectOf(alt.Groups["subj"].Value) is not { } subject) return null;
                var count = CountOf(alt);
                if ((count > 1) != IsPluralSubject(alt.Groups["subj"].Value)) return null;
                return new Info(count, subject, Alternative: true);
            }
        }
        return null;
    }

    internal static bool IsLine(string line, string name)
    {
        var trimmed = line.Trim();
        return ReturnFirst().Match(trimmed) is { Success: true } match
            && (match.Groups["who"].Value == "this spell" || match.Groups["who"].Value == name)
            && SubjectOf(match.Groups["subj"].Value) is not null
            || ReturnAlternative().Match(trimmed) is { Success: true } alt
            && alt.Groups["who"].Value == name
            && SubjectOf(alt.Groups["subj"].Value) is not null;
    }

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(ReturnMode, StringComparer.Ordinal) == true;

    internal static bool MatchesSubject(MatchState state, CardInstance card, SubjectKind subject) => subject switch
    {
        SubjectKind.Creature => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
        SubjectKind.Land => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
        SubjectKind.Island => MagicRules.HasCurrentLandSubtype(state, card, MagicBasicLands.Island),
        SubjectKind.Plains => MagicRules.HasCurrentLandSubtype(state, card, MagicBasicLands.Plains),
        SubjectKind.Swamp => MagicRules.HasCurrentLandSubtype(state, card, MagicBasicLands.Swamp),
        SubjectKind.Mountain => MagicRules.HasCurrentLandSubtype(state, card, MagicBasicLands.Mountain),
        SubjectKind.Forest => MagicRules.HasCurrentLandSubtype(state, card, MagicBasicLands.Forest),
        _ => true,
    };

    /// <summary>Every permanent controlled by the player that can be returned for this cost.</summary>
    internal static IReadOnlyList<CardInstanceId> Eligible(MatchState state, PlayerId player, CardInstanceId source, Info info) =>
        state.Battlefields.Where(card => card.Controller == player && card.Id != source && MatchesSubject(state, card, info.Subject))
            .Select(card => card.Id).ToArray();

    internal static string? Error(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen, Info info)
    {
        if (chosen.Count != info.Count || chosen.Distinct().Count() != chosen.Count)
            return $"Return exactly {(info.Count switch { 1 => "a", 2 => "two", 3 => "three", var n => n.ToString(System.Globalization.CultureInfo.InvariantCulture) })} permanent{(info.Count > 1 ? "s" : string.Empty)} as the additional cost.";
        foreach (var id in chosen)
        {
            if (id == source || state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card
                || card.Controller != player || !MatchesSubject(state, card, info.Subject))
                return "Return a permanent you control of the printed kind as the additional cost.";
        }
        return null;
    }
}

public sealed partial class MagicRules
{
    private string? CastReturnError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var definition = state.Cards.GetDefinition(source);
        return CastReturn.Of(definition) is { } info
            ? CastReturn.Error(state, player, source, chosen, info)
            : "This spell has no return additional cost.";
    }

    // Return additional cost variants of one cast offer base (see CastReturn).
    private IEnumerable<LegalAction> CastReturnOffers(MatchState state, PlayCardAction play)
    {
        var definition = state.Cards.GetDefinition(play.Card);
        if (CastReturn.Of(definition) is not { } info) yield break;
        var eligible = CastReturn.Eligible(state, play.Player, play.Card, info);
        if (info.Count == 1)
        {
            foreach (var returned in eligible)
            {
                var paid = play with { ChosenModes = [.. play.ChosenModes, CastReturn.ReturnMode], ChosenCostCards = [returned] };
                if (Validate(state, paid).Accepted)
                    yield return new LegalAction(paid, $"Cast {definition.Name} (return)", definition.Name);
            }
        }
        else if (info.Count == 2)
        {
            for (var first = 0; first < eligible.Count; first++)
                for (var second = first + 1; second < eligible.Count; second++)
                {
                    var paid = play with { ChosenModes = [.. play.ChosenModes, CastReturn.ReturnMode], ChosenCostCards = [eligible[first], eligible[second]] };
                    if (Validate(state, paid).Accepted)
                        yield return new LegalAction(paid, $"Cast {definition.Name} (return two)", definition.Name);
                }
        }
        else
        {
            for (var first = 0; first < eligible.Count; first++)
                for (var second = first + 1; second < eligible.Count; second++)
                    for (var third = second + 1; third < eligible.Count; third++)
                    {
                        var paid = play with { ChosenModes = [.. play.ChosenModes, CastReturn.ReturnMode], ChosenCostCards = [eligible[first], eligible[second], eligible[third]] };
                        if (Validate(state, paid).Accepted)
                            yield return new LegalAction(paid, $"Cast {definition.Name} (return three)", definition.Name);
                    }
        }
    }
}
