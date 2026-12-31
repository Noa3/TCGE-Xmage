// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "{T}: Add {G} for each Elf you control." - a mana ability whose amount is counted when it resolves (CR 106.4, 605):
/// permanents of a card type or creature type you control or on the battlefield, or counters of a kind on the source.
/// </summary>
internal static partial class ScaledManaActivation
{
    [GeneratedRegex(@"\AAdd \{(?<color>[WUBRGC])\} for each (?<what>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\A(?<kind>[a-z+/\-0-9]+) counter on (?<who>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterOnSource();

    [GeneratedRegex(@"\A(?<type>[A-Za-z]+) (?<where>you control|on the battlefield)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Permanents();

    [GeneratedRegex(@"\A(?<what>.+?) in your graveyard\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardCount();

    [GeneratedRegex(@"\AAdd X mana of any one color, where X is the number of (?<kind>[a-z]+) counters on (?<who>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnyColorScaled();

    internal static ICardAbility? Read(XmageCard card, string text, string body, IReadOnlyList<ICost> costs)
    {
        // "Add X mana of any one color, where X is the number of charge counters on ~" (The Eternity Elevator).
        if (AnyColorScaled().Match(body) is { Success: true } anyColor
            && (anyColor.Groups["who"].Value == card.Name || anyColor.Groups["who"].Value is "this artifact" or "this creature" or "this permanent"))
            return new ActivatedAbility($"{card.Id}:ability", body.TrimEnd('.'), costs, Array.Empty<ITargetSpec>(),
                [new ScaledChosenColorManaEffect(new CountCountersOnSource(anyColor.Groups["kind"].Value))], text, isManaAbility: true);
        if (Sentence().Match(body) is not { Success: true } sentence) return null;
        var color = sentence.Groups["color"].Value switch
        {
            "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black, "R" => MagicColors.Red,
            "G" => MagicColors.Green, _ => MagicColors.Colorless,
        };
        var what = sentence.Groups["what"].Value;
        IDynamicValue? count = null;
        if (CounterOnSource().Match(what) is { Success: true } counter
            && (counter.Groups["who"].Value == card.Name || counter.Groups["who"].Value is "this artifact" or "this creature"))
            count = new CountCountersOnSource(counter.Groups["kind"].Value);
        else if (GraveyardCount().Match(what) is { Success: true } graveyard)
        {
            // "for each black creature card in your graveyard": the subject minus its trailing "card".
            var subject = graveyard.Groups["what"].Value.Trim();
            if (subject.EndsWith(" card", StringComparison.Ordinal)) subject = subject[..^5].TrimEnd();
            if (PermanentSubject.ReadLookBack(subject) is not null) count = new CountGraveyardSubject(subject);
        }
        else if (what == "card you've drawn this turn")
            // "Add {C} for each card you've drawn this turn." (Kydele): the resource mirror of
            // the second-draw count, read for the activating player when the ability resolves.
            count = new CardsDrawnThisTurnValue();
        else if (Permanents().Match(what) is { Success: true } permanents)
        {
            var type = permanents.Groups["type"].Value;
            var controlled = permanents.Groups["where"].Value == "you control";
            count = type switch
            {
                "creature" or "artifact" or "enchantment" or "land" or "planeswalker" => new CountControlledTypePermanents(
                    char.ToUpperInvariant(type[0]) + type[1..], controlled),
                _ when char.IsUpper(type[0]) && CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(type))
                    => new CountSubtypePermanents(type, controlled),
                _ => null,
            };
        }
        if (count is null) return null;
        return new ActivatedAbility($"{card.Id}:ability", body.TrimEnd('.'), costs, Array.Empty<ITargetSpec>(),
            [new ScaledManaEffect(color, count)], text, isManaAbility: true);
    }
}

/// <summary>Counts cards in the controller's graveyard matching a printed subject ("black creature").</summary>
public sealed record CountGraveyardSubject(string Subject) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        PermanentSubject.ReadLookBack(Subject) is { } test
            ? state.Zone(ZoneId.Of(ZoneKind.Graveyard, resolution.Controller)).Order
                .Count(id => state.Cards.TryGet(id) is { } card && test(state, card, resolution.Controller))
            : 0;

    public string Describe() => $"{Subject} in your graveyard";
}

/// <summary>Cards the controller has drawn this turn (the resource mirror of the second-draw count).</summary>
public sealed record CardsDrawnThisTurnValue : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Player(resolution.Controller).Resources[InterveningIfGate.CardsDrawnTurnKey];

    public string Describe() => "card you've drawn this turn";
}

/// <summary>Counts current permanents of a card type (creature, artifact, enchantment, land, planeswalker).</summary>
public sealed record CountControlledTypePermanents(string CardType, bool ControlledOnly = true) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(card => (!ControlledOnly || card.Controller == resolution.Controller)
            && MagicRules.HasCurrentType(state, card.Id, CardType));

    public string Describe() => ControlledOnly ? $"{CardType.ToLowerInvariant()} you control" : $"{CardType.ToLowerInvariant()} on the battlefield";
}
