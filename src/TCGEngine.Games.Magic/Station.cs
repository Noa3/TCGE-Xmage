// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Station (CR 702.184): "Tap another untapped creature you control: Put a number of charge counters on this permanent equal to the
/// tapped creature's power. Activate only as a sorcery." Station symbols "STATION N+" (CR 721): as long as the permanent has N or
/// more charge counters it has the band's abilities, and a Spacecraft with a power/toughness box is an artifact creature with that
/// power and toughness once it reaches the band printing the box. The tapped creature's power is captured as the ability is
/// activated (SacrificedValue); band keywords and statics are conditioned StaticCreatureGrants programs, band activations carry
/// StationBandCondition, and the creature box applies through MagicRules.Animated and BaseCreatureStat.
/// </summary>
internal static partial class Station
{
    internal const string Counter = "charge";

    [GeneratedRegex(@"\AStation(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\ASTATION (?<min>\d{1,2})\+\z", RegexOptions.CultureInvariant)]
    private static partial Regex BandHead();

    [GeneratedRegex(@"\A(?<p>\d{1,2})/(?<t>\d{1,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Stats();

    internal sealed record Band(int Min, IReadOnlyList<string> Lines);

    internal sealed record Craft(IReadOnlyList<Band> Bands, (int Power, int Toughness, int Min)? Creature, IReadOnlySet<string> BandLines);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Craft?> Cache = new(StringComparer.Ordinal);

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static Craft? Of(string oracleText) => !oracleText.Contains("STATION ", StringComparison.Ordinal) ? null
        : Cache.GetOrAdd(oracleText, text =>
        {
            var fields = text.Split('$').Select(field => field.Trim()).ToArray();
            if (!fields.Any(IsLine)) return null;
            var bands = new List<Band>();
            var bandLines = new HashSet<string>(StringComparer.Ordinal);
            (int, int, int)? creature = null;
            for (var i = 0; i < fields.Length; i++)
            {
                if (BandHead().Match(fields[i]) is not { Success: true } head) continue;
                var min = int.Parse(head.Groups["min"].Value, CultureInfo.InvariantCulture);
                var lines = new List<string>();
                var j = i + 1;
                for (; j < fields.Length && !BandHead().IsMatch(fields[j]); j++)
                {
                    if (fields[j].Length == 0) continue;
                    if (Stats().Match(fields[j]) is { Success: true } stats)
                    {
                        if (creature is not null) return null;
                        creature = (int.Parse(stats.Groups["p"].Value, CultureInfo.InvariantCulture), int.Parse(stats.Groups["t"].Value, CultureInfo.InvariantCulture), min);
                    }
                    else lines.Add(fields[j]);
                    bandLines.Add(fields[j]);
                }
                bandLines.Add(fields[i]);
                bands.Add(new Band(min, lines));
                i = j - 1;
            }
            return bands.Count == 0 ? null : new Craft(bands, creature, bandLines);
        });

    [GeneratedRegex(@"\AWhenever (?<who>this Spacecraft|this creature|this vehicle|[A-Z][^,]*?) (?:attacks|blocks|attacks or blocks|deals combat damage(?: to a player| to a player or battle)?|becomes blocked)(?: while [^,]+)?, ",
        RegexOptions.CultureInvariant)]
    private static partial Regex SelfCombatHead();

    /// <summary>
    /// A self-combat trigger ("Whenever this Spacecraft attacks, ...") in a band at or below the creature box's threshold: it can
    /// only trigger while the Spacecraft is a creature, so the band's condition already holds and it reads as an ordinary trigger.
    /// </summary>
    internal static bool IsImpliedCombatTrigger(Craft craft, string line, string name)
    {
        if (craft.Creature is not { } box) return false;
        if (craft.Bands.FirstOrDefault(band => band.Lines.Contains(line)) is not { } band || band.Min > box.Min) return false;
        // "Whenever you attack, ..." (Dawnsire): the Spacecraft can only attack once it is a creature.
        if (line.StartsWith("Whenever you attack, ", StringComparison.Ordinal)) return true;
        if (SelfCombatHead().Match(line) is not { Success: true } head) return false;
        var who = head.Groups["who"].Value;
        return who is "this Spacecraft" or "this creature" or "this vehicle"
            || who == name
            || name.Contains(',') && who == name[..name.IndexOf(',')];
    }

    internal static ActivatedAbility Ability(XmageCard card, string text) =>
        new($"{card.Id}:station", "Station", [new StationCost()], [], [new StationChargeEffect()], text,
            activation: [SorceryTimingCondition.Instance]);

    internal static bool IsAbility(ICardAbility ability) => ability is ActivatedAbility { Costs: [StationCost], Effects: [StationChargeEffect] };

    internal static bool CanTap(MatchState state, PlayerId payer, CardInstanceId source, CardInstanceId id) =>
        id != source && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } card && card.Controller == payer
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);

    internal static string? Error(MatchState state, PlayerId payer, CardInstanceId source, IReadOnlyList<CardInstanceId>? chosen) =>
        chosen is [var tapped] && CanTap(state, payer, source, tapped) ? null : "Station taps one other untapped creature you control.";

    internal static IEnumerable<IReadOnlyList<CardInstanceId>> Choices(MatchState state, PlayerId payer, CardInstanceId source) =>
        state.Battlefields.Where(card => CanTap(state, payer, source, card.Id)).Select(card => (IReadOnlyList<CardInstanceId>)[card.Id]).ToArray();

    internal static bool IsCreature(MatchState state, CardInstance card, IReadOnlyList<string> unanimatedTypes) =>
        card.Zone.Kind == ZoneKind.Battlefield && !card.IsFaceDown
        && unanimatedTypes.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase)
        && !unanimatedTypes.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
        && Of(state.Cards.GetDefinition(card.Id).OracleText) is { Creature: { } box } && card.CounterTotal(Counter) >= box.Min;
}

internal sealed record StationCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "tap another untapped creature you control";
}

/// <summary>Charge counters equal to the power the tapped creature had as the ability was activated.</summary>
internal sealed class StationChargeEffect : EffectComponent
{
    public override string Id => "station";
    public override string Describe() => "put charge counters equal to the tapped creature's power on this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var power = SacrificedValue.Of(context.State, context.Resolution, "power");
        if (power > 0) context.Runtime.AddCounter(source.Id, Station.Counter, power);
    }
}

/// <summary>A station band's activated ability: activatable only while the source has enough charge counters.</summary>
internal sealed class StationBandCondition(int min) : ICondition
{
    internal int Min { get; } = min;
    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source && source.CounterTotal(Station.Counter) >= Min;
    public string Describe() => $"it has {Min} or more charge counters";
}

public sealed partial class MagicRules
{
    // CR 721: a Spacecraft past its creature box's threshold has that base power and toughness.
    private static (int Power, int Toughness)? StationStats(CardInstance card, CardDefinition definition) =>
        card.Zone.Kind == ZoneKind.Battlefield && Station.Of(definition.OracleText) is { Creature: { } box } && card.CounterTotal(Station.Counter) >= box.Min
            ? (box.Power, box.Toughness) : null;
}
