// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast this spell, tap an untapped artifact you control or pay {1}."
/// (Disruption Protocol) and "..., blight 2 or pay {1}." (Wild Unraveling): a mandatory
/// additional cost announced with the cast - the tapped artifact (or the blighted permanent,
/// which receives the counters) as a chosen cost card, or the printed generic amount added in
/// SpellCostFor. The plain cast is refused in ValidatePlayCard.
/// </summary>
internal static partial class CastTapOrPay
{
    internal const string TapMode = "magic.cast-tap";
    internal const string BlightMode = "magic.cast-blight";
    internal const string PayMode = "magic.cast-or-pay";

    internal enum CostKind { TapArtifact, Blight }

    internal sealed record Info(CostKind Kind, int Counters, int PayAmount);

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), tap an untapped artifact you control or pay \{(?<pay>\d+)\}\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TapFirst();

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), blight (?<n>\d+) or pay \{(?<pay>\d+)\}\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlightFirst();

    private static bool WhoMatches(Match match, string name)
    {
        var who = match.Groups["who"].Value;
        return who == "this spell" || who == name;
    }

    internal static Info? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            var trimmed = field.Trim();
            if (TapFirst().Match(trimmed) is { Success: true } tap && WhoMatches(tap, definition.Name)
                && int.TryParse(tap.Groups["pay"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var tapPay))
                return new Info(CostKind.TapArtifact, 0, tapPay);
            if (BlightFirst().Match(trimmed) is { Success: true } blight && WhoMatches(blight, definition.Name)
                && int.TryParse(blight.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var counters)
                && int.TryParse(blight.Groups["pay"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var blightPay))
                return new Info(CostKind.Blight, counters, blightPay);
        }
        return null;
    }

    internal static bool IsLine(string line, string name)
    {
        var trimmed = line.Trim();
        return TapFirst().Match(trimmed) is { Success: true } tap && WhoMatches(tap, name)
            || BlightFirst().Match(trimmed) is { Success: true } blight && WhoMatches(blight, name);
    }

    internal static bool IsTapChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(TapMode, StringComparer.Ordinal) == true;

    internal static bool IsBlightChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(BlightMode, StringComparer.Ordinal) == true;

    internal static bool IsPayChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(PayMode, StringComparer.Ordinal) == true;

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        IsTapChosen(choices) || IsBlightChosen(choices) || IsPayChosen(choices);

    /// <summary>Every permanent that can be tapped (an untapped artifact you control) for this cost.</summary>
    internal static IReadOnlyList<CardInstanceId> EligibleTap(MatchState state, PlayerId player, CardInstanceId source) =>
        state.Battlefields.Where(card => card.Controller == player && card.Id != source && !card.IsTapped
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact)).Select(card => card.Id).ToArray();

    /// <summary>Every permanent you control that can receive the blight counters.</summary>
    internal static IReadOnlyList<CardInstanceId> EligibleBlight(MatchState state, PlayerId player, CardInstanceId source) =>
        state.Battlefields.Where(card => card.Controller == player && card.Id != source).Select(card => card.Id).ToArray();
}

public sealed partial class MagicRules
{
    private string? CastTapError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var definition = state.Cards.GetDefinition(source);
        if (CastTapOrPay.Of(definition) is not { Kind: CastTapOrPay.CostKind.TapArtifact })
            return "This spell has no tap additional cost.";
        return chosen.Count == 1 && chosen[0] != source
            && CastTapOrPay.EligibleTap(state, player, source).Contains(chosen[0])
            ? null : "Tap an untapped artifact you control as the additional cost.";
    }

    private string? CastBlightError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var definition = state.Cards.GetDefinition(source);
        if (CastTapOrPay.Of(definition) is not { Kind: CastTapOrPay.CostKind.Blight })
            return "This spell has no blight additional cost.";
        return chosen.Count == 1 && chosen[0] != source
            && CastTapOrPay.EligibleBlight(state, player, source).Contains(chosen[0])
            ? null : "Blight a permanent you control as the additional cost.";
    }

    // Tap/blight-or-pay variants of one cast offer base (see CastTapOrPay).
    private IEnumerable<LegalAction> CastTapOrPayOffers(MatchState state, PlayCardAction play)
    {
        var definition = state.Cards.GetDefinition(play.Card);
        if (CastTapOrPay.Of(definition) is not { } info) yield break;
        if (info.Kind == CastTapOrPay.CostKind.TapArtifact)
        {
            foreach (var victim in CastTapOrPay.EligibleTap(state, play.Player, play.Card))
            {
                var paid = play with { ChosenModes = [.. play.ChosenModes, CastTapOrPay.TapMode], ChosenCostCards = [victim] };
                if (Validate(state, paid).Accepted)
                    yield return new LegalAction(paid, $"Cast {definition.Name} (tap)", definition.Name);
            }
        }
        else
        {
            foreach (var victim in CastTapOrPay.EligibleBlight(state, play.Player, play.Card))
            {
                var paid = play with { ChosenModes = [.. play.ChosenModes, CastTapOrPay.BlightMode], ChosenCostCards = [victim] };
                if (Validate(state, paid).Accepted)
                    yield return new LegalAction(paid, $"Cast {definition.Name} (blight)", definition.Name);
            }
        }
        var payCast = play with { ChosenModes = [.. play.ChosenModes, CastTapOrPay.PayMode] };
        if (Validate(state, payCast).Accepted)
            yield return new LegalAction(payCast, $"Cast {definition.Name} (pay)", definition.Name);
    }
}
