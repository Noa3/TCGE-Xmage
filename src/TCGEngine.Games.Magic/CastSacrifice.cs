// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast this spell, sacrifice a creature." (Bone Splinters, Altar's
/// Reap, Artillerize, Angelic Purge, ...) and its or-pay / or-discard variants (Betrayer's
/// Bargain, Annihilating Glare, Bone Shards): a mandatory additional cost announced with the
/// cast - the sacrificed permanents (or the discarded card) as chosen cost cards, or the pay
/// shape's generic amount added in SpellCostFor. The plain cast is refused in ValidatePlayCard.
/// </summary>
internal static partial class CastSacrifice
{
    internal const string SacrificeMode = "magic.cast-sacrifice";
    internal const string PayMode = "magic.cast-sacrifice-pay";
    internal const string DiscardMode = "magic.cast-sacrifice-discard";
    internal const string ModePrefix = "magic.cast-sacrifice";

    internal enum SubjectKind { Creature, ArtifactOrCreature, Permanent, BluePermanent, CreatureOrEnchantment }

    internal sealed record Info(int Count, SubjectKind Subject, bool HasPayAlternative, int PayAmount, bool HasDiscardAlternative);

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), sacrifice (?:(?<count>a|an|two) )?(?<subj>.+?)(?: or pay \{(?<pay>\d+)\}| or discard a card)?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SacrificeFirst();

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), pay \{(?<pay>\d+)\} or sacrifice (?:(?<count>a|an|two) )?(?<subj>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PayFirst();

    private static SubjectKind? SubjectOf(string subject) => subject switch
    {
        "creature" or "creatures" => SubjectKind.Creature,
        "artifact or creature" => SubjectKind.ArtifactOrCreature,
        "permanent" => SubjectKind.Permanent,
        "blue permanent" => SubjectKind.BluePermanent,
        "creature or enchantment" => SubjectKind.CreatureOrEnchantment,
        _ => null,
    };

    private static bool WhoMatches(Match match, CardDefinition definition)
    {
        var who = match.Groups["who"].Value;
        return who == "this spell" || who == definition.Name;
    }

    internal static Info? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            var trimmed = field.Trim();
            if (SacrificeFirst().Match(trimmed) is { Success: true } first && WhoMatches(first, definition))
            {
                if (SubjectOf(first.Groups["subj"].Value) is not { } subject) return null;
                var count = first.Groups["count"].Success && first.Groups["count"].Value == "two" ? 2 : 1;
                var hasPay = first.Groups["pay"].Success;
                var pay = hasPay && int.TryParse(first.Groups["pay"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ? amount : 0;
                var discard = trimmed.Contains(" or discard a card.", StringComparison.Ordinal);
                if (discard && subject != SubjectKind.Creature) return null;
                // The plain mandatory sacrifice is CastingSacrificeCost's (its SacrificeCost program)
                // for spells; this reader owns the shapes that system cannot say: or-pay, or-discard,
                // the blue-permanent subject its sentence does not list - and the plain shape on a
                // permanent, which has no spell program to carry a SacrificeCost (Demon of Catastrophes).
                if (!hasPay && !discard && subject != SubjectKind.BluePermanent)
                    return MagicCardTypes.IsPermanent(definition.Types) ? new Info(count, subject, false, 0, false) : null;
                return new Info(count, subject, hasPay, pay, discard);
            }
            if (PayFirst().Match(trimmed) is { Success: true } payFirst && WhoMatches(payFirst, definition))
            {
                if (SubjectOf(payFirst.Groups["subj"].Value) is not { } subject) return null;
                var count = payFirst.Groups["count"].Success && payFirst.Groups["count"].Value == "two" ? 2 : 1;
                var pay = int.TryParse(payFirst.Groups["pay"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ? amount : 0;
                return new Info(count, subject, true, pay, false);
            }
        }
        return null;
    }

    internal static bool IsLine(string line, string name)
    {
        var trimmed = line.Trim();
        for (var variant = 0; variant < 2; variant++)
        {
            var regex = variant == 0 ? SacrificeFirst() : PayFirst();
            if (regex.Match(trimmed) is { Success: true } match
                && (match.Groups["who"].Value == "this spell" || match.Groups["who"].Value == name)
                && SubjectOf(match.Groups["subj"].Value) is { } subject
                && (variant == 1
                    || trimmed.Contains(" or pay {", StringComparison.Ordinal)
                    || trimmed.Contains(" or discard a card", StringComparison.Ordinal)
                    || subject == SubjectKind.BluePermanent))
                return true;
        }
        return false;
    }

    /// <summary>Whether this line is the plain mandatory sacrifice shape (no or-pay/or-discard tail).</summary>
    internal static bool IsPlainLine(string line, string name)
    {
        var trimmed = line.Trim();
        return SacrificeFirst().Match(trimmed) is { Success: true } match
            && (match.Groups["who"].Value == "this spell" || match.Groups["who"].Value == name)
            && SubjectOf(match.Groups["subj"].Value) is not null
            && !match.Groups["pay"].Success
            && !trimmed.Contains(" or discard", StringComparison.Ordinal);
    }

    internal static bool IsSacrificeChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(SacrificeMode, StringComparer.Ordinal) == true;

    internal static bool IsPayChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(PayMode, StringComparer.Ordinal) == true;

    internal static bool IsDiscardChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(DiscardMode, StringComparer.Ordinal) == true;

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        IsSacrificeChosen(choices) || IsPayChosen(choices) || IsDiscardChosen(choices);

    internal static bool MatchesSubject(MatchState state, CardInstance card, SubjectKind subject) => subject switch
    {
        SubjectKind.Creature => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
        SubjectKind.ArtifactOrCreature => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact)
            || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
        SubjectKind.Permanent => true,
        SubjectKind.BluePermanent => MagicRules.HasCurrentColor(state, card.Id, "blue"),
        SubjectKind.CreatureOrEnchantment => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment),
        _ => false,
    };

    /// <summary>Every permanent controlled by the player that can be sacrificed for this cost, in battlefield order.</summary>
    internal static IReadOnlyList<CardInstanceId> Eligible(MatchState state, PlayerId player, CardInstanceId source, Info info) =>
        state.Battlefields.Where(card => card.Controller == player && card.Id != source && MatchesSubject(state, card, info.Subject))
            .Select(card => card.Id).ToArray();
}

internal static partial class ImportedTextCoverage
{
    // A permanent whose only unreadable line is its cast-sacrifice additional cost: the cost is
    // paid by the cast machinery, and every other printed line was read.
    internal static bool AcceptCastSacrificePermanent(MagicCardPool pool, CardDefinition definition, int unreadableLines) =>
        unreadableLines == 1 && MagicCardTypes.IsPermanent(definition.Types) && CastSacrifice.Of(definition) is not null;
}

public sealed partial class MagicRules
{
    // The discard shape's chosen card (Bone Shards): exactly one other card from hand.
    private string? CastDiscardError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        chosen.Count == 1 && chosen[0] != source
        && state.Cards.TryGet(chosen[0]) is { Zone.Kind: ZoneKind.Hand } card && card.Controller == player
            ? null : "Discard a card from your hand as the additional cost.";

    private string? CastSacrificeError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var definition = state.Cards.GetDefinition(source);
        if (CastSacrifice.Of(definition) is not { } info) return "This spell has no sacrifice additional cost.";
        if (chosen.Count != info.Count || chosen.Distinct().Count() != chosen.Count)
            return $"Sacrifice exactly {(info.Count == 2 ? "two" : "a")} permanent{(info.Count == 2 ? "s" : string.Empty)} as the additional cost.";
        foreach (var id in chosen)
        {
            if (id == source || state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card
                || card.Controller != player || !CastSacrifice.MatchesSubject(state, card, info.Subject))
                return "Sacrifice a permanent you control of the printed kind as the additional cost.";
        }
        return null;
    }

    // Sacrifice/discard/pay variants of one cast offer base (see CastSacrifice).
    private IEnumerable<LegalAction> CastSacrificeOffers(MatchState state, PlayCardAction play)
    {
        var definition = state.Cards.GetDefinition(play.Card);
        if (CastSacrifice.Of(definition) is not { } info) yield break;
        var eligible = CastSacrifice.Eligible(state, play.Player, play.Card, info);
        if (info.Count == 1)
        {
            foreach (var victim in eligible)
            {
                var paid = play with { ChosenModes = [.. play.ChosenModes, CastSacrifice.SacrificeMode], ChosenCostCards = [victim] };
                if (Validate(state, paid).Accepted)
                    yield return new LegalAction(paid, $"Cast {definition.Name} (sacrifice)", definition.Name);
            }
        }
        else
        {
            for (var first = 0; first < eligible.Count; first++)
                for (var second = first + 1; second < eligible.Count; second++)
                {
                    var paid = play with { ChosenModes = [.. play.ChosenModes, CastSacrifice.SacrificeMode], ChosenCostCards = [eligible[first], eligible[second]] };
                    if (Validate(state, paid).Accepted)
                        yield return new LegalAction(paid, $"Cast {definition.Name} (sacrifice two)", definition.Name);
                }
        }
        if (info.HasPayAlternative)
        {
            var paid = play with { ChosenModes = [.. play.ChosenModes, CastSacrifice.PayMode] };
            if (Validate(state, paid).Accepted)
                yield return new LegalAction(paid, $"Cast {definition.Name} (pay)", definition.Name);
        }
        if (info.HasDiscardAlternative)
            foreach (var discardCard in state.Zone(ZoneId.Of(ZoneKind.Hand, play.Player)).Order.Where(candidate => candidate != play.Card))
            {
                var paid = play with { ChosenModes = [.. play.ChosenModes, CastSacrifice.DiscardMode], ChosenCostCards = [discardCard] };
                if (Validate(state, paid).Accepted)
                    yield return new LegalAction(paid, $"Cast {definition.Name} (discard)", definition.Name);
            }
    }
}
