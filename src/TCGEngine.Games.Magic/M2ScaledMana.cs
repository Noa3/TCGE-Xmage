// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Choose a color. Add an amount of mana of that color equal to ..." and the counted forms of
/// "Add an amount ... equal to" (CR 106.4, 107.1, 605).
/// </summary>
/// <remarks>
/// Extends the counted-mana reader to the forms that name a colour when the ability resolves
/// (devotion, chosen creature type, charge counters) and to the fixed-colour "equal to X's power"
/// and "one mana of each colour among permanents you control" forms.
/// </remarks>
internal static partial class M2ScaledMana
{
    [GeneratedRegex(@"\AFor each color among permanents you control, add one mana of that color\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex EachColorBody();

    [GeneratedRegex(@"\AAdd an amount of \{(?<color>[WUBRGC])\} equal to (?<who>.+?)'s power\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex FixedColorPowerBody();

    [GeneratedRegex(@"\AAdd X mana of any one color, where X is (?<who>.+?)'s power\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnyColorPowerBody();

    [GeneratedRegex(@"\AAdd X mana of any one color, where X is the number of (?<what>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnyColorCountBody();

    [GeneratedRegex(@"\AChoose a color\. Add an amount of mana of that color equal to your devotion to that color\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DevotionBody();

    [GeneratedRegex(@"\AChoose a color\. Add one mana of that color for each (?<kind>[a-z]+) counter on (?<who>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ChosenColorCounterBody();

    [GeneratedRegex(@"\AChoose a color\. Add an amount of mana of that color equal to the number of creatures you control of the chosen type\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ChosenTypeBody();

    internal static ActivatedAbility? TryReadMana(XmageCard card, string text, Func<string, IReadOnlyList<ICost>?> readCosts)
    {
        var colon = text.IndexOf(':');
        if (colon <= 0) return null;
        var costs = readCosts(text[..colon]);
        if (costs is not { Count: > 0 }) return null;
        return Read(card, text, text[(colon + 1)..].Trim(), costs);
    }

    internal static ActivatedAbility? Read(XmageCard card, string text, string body, IReadOnlyList<ICost> costs)
    {
        body = ExactActivationBody.WithoutReminder(body);
        if (EachColorBody().IsMatch(body))
            return Build(card, text, costs, "for each color among permanents you control, add one mana of that color",
                new DistinctColorManaEffect());

        if (FixedColorPowerBody().Match(body) is { Success: true } fixedPower && IsSelf(card, fixedPower.Groups["who"].Value)
            && ColorOfSymbol(fixedPower.Groups["color"].Value) is { } fixedColor)
        {
            var value = new NamedSourcePower(fixedPower.Groups["who"].Value);
            return Build(card, text, costs, new EqualAmountManaEffect(fixedColor, value).Describe(),
                new EqualAmountManaEffect(fixedColor, value));
        }

        if (AnyColorPowerBody().Match(body) is { Success: true } anyPower && IsSelf(card, anyPower.Groups["who"].Value))
            return Build(card, text, costs, "add X mana of any one color, where X is that permanent's power",
                new ScaledChosenColorManaEffect(new NamedSourcePower(anyPower.Groups["who"].Value)));

        if (AnyColorCountBody().Match(body) is { Success: true } count
            && CountValue(card, count.Groups["what"].Value) is { } counted)
            return Build(card, text, costs, $"add X mana of any one color, where X is {counted.Describe()}",
                new ScaledChosenColorManaEffect(counted));

        if (DevotionBody().IsMatch(body))
            return Build(card, text, costs, "choose a color; add an amount of mana of that color equal to your devotion to that color",
                new ScaledChosenColorManaEffect(new DevotionToChosenColor()));

        if (ChosenColorCounterBody().Match(body) is { Success: true } counters && IsSelf(card, counters.Groups["who"].Value))
            return Build(card, text, costs,
                $"choose a color; add one mana of that color for each {counters.Groups["kind"].Value} counter on this permanent",
                new ScaledChosenColorManaEffect(new CountCountersOnSource(counters.Groups["kind"].Value)));

        if (ChosenTypeBody().IsMatch(body))
            return Build(card, text, costs,
                "choose a color; add an amount of mana of that color equal to the number of creatures you control of the chosen type",
                new ScaledChosenColorManaEffect(new ChosenTypeCreatureCount()));

        return null;
    }

    private static ActivatedAbility Build(XmageCard card, string text, IReadOnlyList<ICost> costs, string described, IEffect effect) =>
        new($"{card.Id}:m2_scaled_mana", described, costs, Array.Empty<ITargetSpec>(), [effect], text, isManaAbility: true);

    private static bool IsSelf(XmageCard card, string who) =>
        who.Equals(card.Name, StringComparison.OrdinalIgnoreCase)
        || card.Name.Contains(',') && who.Equals(card.Name[..card.Name.IndexOf(',')], StringComparison.OrdinalIgnoreCase)
        || who is "this creature" or "this artifact" or "this permanent" or "this land" or "~";

    private static MagicColors? ColorOfSymbol(string symbol) => symbol switch
    {
        "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
        "R" => MagicColors.Red, "G" => MagicColors.Green, "C" => MagicColors.Colorless,
        _ => null,
    };

    private static IDynamicValue? CountValue(XmageCard card, string what)
    {
        if (what.EndsWith(" on the battlefield", StringComparison.Ordinal))
        {
            var word = what[..^" on the battlefield".Length];
            return Subtype(word) is { } subtype ? new CountSubtypePermanents(subtype, ControlledOnly: false) : null;
        }

        if (what.EndsWith(" you control", StringComparison.Ordinal))
        {
            var word = what[..^" you control".Length];
            if (word.StartsWith("other ", StringComparison.Ordinal) && Subtype(word[6..]) is { } other)
                return new OtherSubtypePermanents(other);
            if (Subtype(word) is { } subtype)
                return new CountSubtypePermanents(subtype);
            var type = word.Trim() switch
            {
                "enchantment" or "enchantments" => "Enchantment",
                "artifact" or "artifacts" => "Artifact",
                "land" or "lands" => "Land",
                "creature" or "creatures" => "Creature",
                "planeswalker" or "planeswalkers" => "Planeswalker",
                _ => null,
            };
            if (type is not null) return new CountControlledTypePermanents(type);
        }

        return null;
    }

    private static string? Subtype(string printed)
    {
        if (printed.Length == 0) return null;
        var candidates = new List<string> { printed };
        if (printed.EndsWith("ves", StringComparison.Ordinal))
        {
            candidates.Add(printed[..^3] + "f");
            candidates.Add(printed[..^3] + "fe");
        }
        if (printed.EndsWith("ies", StringComparison.Ordinal)) candidates.Add(printed[..^3] + "y");
        if (printed.EndsWith("es", StringComparison.Ordinal)) candidates.Add(printed[..^2]);
        if (printed.EndsWith("s", StringComparison.Ordinal)) candidates.Add(printed[..^1]);
        foreach (var candidate in candidates)
        {
            if (CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(candidate), out var canonical))
                return canonical;
            if (candidate.Equals("Gate", StringComparison.OrdinalIgnoreCase)) return "Gate";
        }
        return null;
    }
}

/// <summary>"For each color among permanents you control, add one mana of that color." (Faeburrow Elder, Bloom Tender).</summary>
internal sealed class DistinctColorManaEffect : EffectComponent
{
    public override string Id => "mana-colors-among-controlled";
    public override string Describe() => "for each color among permanents you control, add one mana of that color";

    public override void Resolve(EffectContext ctx)
    {
        var letters = ctx.State.Battlefields
            .Where(card => card.Controller == ctx.Controller)
            .SelectMany(card => MagicRules.CurrentColorSymbols(ctx.State, card.Id))
            .Select(MagicKeywords.ProtectionColors.SymbolToName)
            .Where(name => name is not "colorless")
            .Distinct(StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        var added = new List<MagicColors>();
        foreach (var color in AddAnyManaEffect.AllColours)
        {
            if (!letters.Contains(color.ToString().ToLowerInvariant())) continue;
            MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, color, 1, ctx.Runtime);
            added.Add(color);
        }
        var card = ctx.State.Cards.TryGet(ctx.Resolution.Source);
        var name = card is null ? "This card" : MagicCardNames.Name(ctx, card);
        ctx.Log(added.Count == 0
            ? $"{name} adds no mana; no permanent you control has a color."
            : $"{name} adds " + string.Join(", ", added.Select(color => $"{{{color.Letter()}}}")) + ".");
    }
}

/// <summary>"Add an amount of {G} equal to Marwyn, the Nurturer's power."</summary>
internal sealed record NamedSourcePower(string PrintedName) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        resolution.Source.IsValid && state.Cards.TryGet(resolution.Source) is { } source
            ? Math.Max(0, MagicRules.PowerOf(state, source)) : 0;

    public string Describe() => $"{PrintedName}'s power";
}

/// <summary>"Add an amount of {color} equal to <value>." (CR 106.4).</summary>
internal sealed class EqualAmountManaEffect(MagicColors color, IDynamicValue amount) : EffectComponent
{
    public override string Id => $"mana_equal:{color}:{amount.Describe()}";
    public override string Describe() => $"add an amount of {{{color.Letter()}}} equal to {amount.Describe()}";

    public override void Resolve(EffectContext ctx)
    {
        var value = amount.Amount(ctx.State, ctx.Resolution);
        var card = ctx.State.Cards.TryGet(ctx.Resolution.Source);
        var name = card is null ? "This card" : MagicCardNames.Name(ctx, card);
        if (value <= 0)
        {
            ctx.Log($"{name} adds no mana.");
            return;
        }
        MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, color, value, ctx.Runtime);
        ctx.Log($"{name} adds {value} {{{color.Letter()}}} mana.");
    }
}

/// <summary>"other Gates you control": a subtype count that leaves the source out (CR 201.5).</summary>
internal sealed record OtherSubtypePermanents(string Subtype) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(card => card.Controller == resolution.Controller
            && card.Id != resolution.Source
            && state.Cards.GetDefinition(card.Id).Types.Any(typeLine =>
                typeLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Any(word => word.Equals(Subtype, StringComparison.OrdinalIgnoreCase))));

    public string Describe() => $"the number of other {Subtype}s you control";
}

/// <summary>"your devotion to that color": devotion to the color announced for the mana ability (CR 700.5).</summary>
internal sealed class DevotionToChosenColor : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var chosen = resolution.ChosenModes.Count > 0 ? AddAnyManaEffect.ParseChosen(resolution.ChosenModes[0]) : null;
        if (chosen is not { } color) return 0;
        var word = color.ToString().ToLowerInvariant();
        return DevotionDrainEffect.DevotionOf(state, resolution.Controller, word);
    }

    public string Describe() => "your devotion to that color";
}

/// <summary>"the number of creatures you control of the chosen type" (Three Tree City).</summary>
internal sealed class ChosenTypeCreatureCount : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        var chosen = resolution.Source.IsValid ? CreatureTypeChoice.Of(state, resolution.Source) : null;
        if (chosen is null) return 0;
        return state.Battlefields.Count(card => card.Controller == resolution.Controller
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && state.Cards.GetDefinition(card.Id) is var definition
            && CountSubtypePermanents.MatchesSubtype(card, definition, chosen, state));
    }

    public string Describe() => "the number of creatures you control of the chosen type";
}
