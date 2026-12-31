// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Crew N (CR 702.122): "Tap any number of untapped creatures you control with total power N or greater: This Vehicle becomes
/// an artifact creature until end of turn." The tapped creatures are the activation's chosen cost cards (summoning-sick ones may
/// crew); the crewed Vehicle is a creature through the same type projection as an animated artifact (MagicRules.Animated).
/// </summary>
internal static partial class Crew
{
    internal const string Kind = "magic.crewed";

    [GeneratedRegex(@"\ACrew (?<n>\d{1,2})(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    // "<name> crews Vehicles as though its power were 2 greater." / "This token saddles Mounts and
    // crews Vehicles as though its power were 2 greater." (Hotshot Mechanic, the Roads' Pilot tokens):
    // a static power bonus for crewing (and saddling, when saddle lands) read off the definition.
    [GeneratedRegex(@"\A(?<who>.+?) (?:crews Vehicles|saddles Mounts and crews Vehicles) as though its power were (?<n>\d{1,2}) greater\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BonusLine();

    internal static bool IsBonusLine(string line, string cardName) =>
        BonusLine().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value is var who
            && (who == cardName || who is "This token" or "This creature" or "~"
                || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')]));

    /// <summary>The extra power this permanent counts as for crewing (and saddling), or zero.</summary>
    internal static int BonusOf(MatchState state, CardInstance card)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        var total = 0;
        foreach (var line in definition.OracleText.Split('$'))
            if (BonusLine().Match(line.Trim()) is { Success: true } match
                && (match.Groups["who"].Value is var who
                    && (who == definition.Name || who is "This token" or "This creature" or "~"
                        || definition.Name.Contains(',') && who == definition.Name[..definition.Name.IndexOf(',')]))
                && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var bonus))
                total += bonus;
        return total;
    }

    /// <summary>"This creature saddles Mounts and crews Vehicles using its toughness rather than its power." (Interface Ace).</summary>
    internal static bool IsToughnessLine(string line, string cardName) =>
        line.Trim() == "This creature saddles Mounts and crews Vehicles using its toughness rather than its power."
        || cardName.Length > 0 && line.Trim() == $"{cardName} saddles Mounts and crews Vehicles using its toughness rather than its power.";

    /// <summary>Power this permanent counts as toward a crew (its own power plus any printed bonus).</summary>
    internal static int CrewPower(MatchState state, CardInstance card)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        var baseValue = definition.OracleText.Contains("using its toughness rather than its power", StringComparison.Ordinal)
            ? MagicRules.ToughnessOf(state, card) : MagicRules.PowerOf(state, card);
        return Math.Max(0, baseValue) + BonusOf(state, card);
    }

    internal static ActivatedAbility? Read(XmageCard card, string line)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match || !card.Types.Contains("Vehicle", StringComparer.Ordinal)) return null;
        var power = int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
        return new ActivatedAbility($"{card.Id}:crew", $"Crew {power}", [new CrewCost(power)], [], [new BecomeCrewedEffect()], line.Trim());
    }

    internal static bool IsCrewed(MatchState state, CardInstance card, IReadOnlyList<string> unanimatedTypes) =>
        card.Zone.Kind == ZoneKind.Battlefield && !card.IsFaceDown
        && unanimatedTypes.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase)
        && !unanimatedTypes.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
        && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber);

    private static bool CanCrew(MatchState state, PlayerId payer, CardInstanceId vehicle, CardInstanceId id) =>
        id != vehicle && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } card && card.Controller == payer
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);

    internal static string? Error(MatchState state, PlayerId payer, CardInstanceId vehicle, CrewCost crew, IReadOnlyList<CardInstanceId>? chosen)
    {
        if (chosen is null || chosen.Count == 0 || chosen.Distinct().Count() != chosen.Count
            || chosen.Any(id => !CanCrew(state, payer, vehicle, id)))
            return "Choose untapped creatures you control other than this Vehicle to crew it.";
        return chosen.Sum(id => CrewPower(state, state.Cards.Get(id))) >= crew.Power ? null
            : $"The crew needs total power {crew.Power} or greater.";
    }

    /// <summary>Minimal crews (no member can be left out), smallest first, at most sixteen offers.</summary>
    internal static IEnumerable<IReadOnlyList<CardInstanceId>> Crews(MatchState state, PlayerId payer, CardInstanceId vehicle, CrewCost crew)
    {
        var candidates = state.Battlefields.Where(card => CanCrew(state, payer, vehicle, card.Id))
            .Select(card => (card.Id, Power: CrewPower(state, card))).Where(c => c.Power > 0 || crew.Power == 0)
            .OrderByDescending(c => c.Power).Take(8).ToArray();
        var found = 0;
        for (var size = 1; size <= Math.Min(4, candidates.Length) && found < 16; size++)
            foreach (var combination in Combinations(candidates.Length, size))
            {
                var members = combination.Select(index => candidates[index]).ToArray();
                var total = members.Sum(member => member.Power);
                if (total < crew.Power || members.Any(member => total - member.Power >= crew.Power)) continue;
                yield return members.Select(member => member.Id).ToArray();
                if (++found >= 16) yield break;
            }
    }

    private static IEnumerable<int[]> Combinations(int n, int k)
    {
        var indices = Enumerable.Range(0, k).ToArray();
        while (true)
        {
            yield return indices.ToArray();
            var i = k - 1;
            while (i >= 0 && indices[i] == n - k + i) i--;
            if (i < 0) yield break;
            indices[i]++;
            for (var j = i + 1; j < k; j++) indices[j] = indices[j - 1] + 1;
        }
    }
}

internal sealed record CrewCost(int Power) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => $"tap untapped creatures with total power {Power} or greater";
}

/// <summary>The source Vehicle becomes an artifact creature until end of turn.</summary>
internal sealed class BecomeCrewedEffect : EffectComponent
{
    public override string Id => "become-crewed";
    public override string Describe() => "this Vehicle becomes an artifact creature until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } vehicle) return;
        vehicle.TurnBound.Add(new TurnBoundEffect(Crew.Kind, null, context.State.TurnNumber));
        context.Log($"{context.State.Cards.GetDefinition(vehicle.Id).Name} becomes an artifact creature until end of turn.");
    }
}
