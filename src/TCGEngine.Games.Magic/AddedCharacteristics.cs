// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "That creature is a black Zombie in addition to its other colors and types." (Rise from the Grave): a resolved spell's
/// indefinite color and subtype addition to the object it just put onto the battlefield (CR 611.2c, layers 4 and 5). Kept as
/// tags on that permanent, so it survives a snapshot; the object that leaves the battlefield is a new object without it
/// (CR 400.7, MagicRules.HandleCardZoneChanged).
/// </summary>
internal static partial class AddedCharacteristics
{
    internal const string TypePrefix = "magic.added-type:";
    internal const string ColorPrefix = "magic.added-color:";

    [GeneratedRegex(@"\A(?:That creature is|It's|It is) an? (?<colors>(?:white|blue|black|red|green)(?: and (?:white|blue|black|red|green))?) (?<types>[A-Z][a-z]+(?: [A-Z][a-z]+)?) in addition to its other colors and types\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    /// <summary>The effect of the sentence (without its final period), or null.</summary>
    internal static AddCharacteristicsToTargetEffect? Read(string sentence)
    {
        if (Sentence().Match(sentence) is not { Success: true } match) return null;
        var types = match.Groups["types"].Value.Split(' ');
        if (types.Any(type => !CreatureTypes.All.Contains(type))) return null;
        var colors = match.Groups["colors"].Value.Split(" and ")
            .Select(color => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(color)).ToArray();
        return new AddCharacteristicsToTargetEffect(colors, types);
    }

    /// <summary>A subtype added until end of turn by a resolved effect (Coercive Recruiter): a turn-bound entry on the permanent,
    /// swept at cleanup with every other until-end-of-turn effect (CR 514.2) and retired when the permanent leaves (CR 400.7).
    /// It is a layer 4 type-changing effect that only adds (CR 613.1d, 205.1b).</summary>
    internal const string TypeUntilEndOfTurnKind = "magic.added-type-until-end-of-turn";

    internal static IReadOnlyList<string> WithTypes(CardInstance card, IReadOnlyList<string> types)
    {
        if (card.Tags.Count == 0 && card.TurnBound.Count == 0) return types;
        List<string>? added = null;
        foreach (var tag in card.Tags)
            if (tag.StartsWith(TypePrefix, StringComparison.Ordinal) && !(added ?? types).Contains(tag[TypePrefix.Length..], StringComparer.OrdinalIgnoreCase))
                (added ??= [.. types]).Add(tag[TypePrefix.Length..]);
        foreach (var effect in card.TurnBound)
            if (effect.Kind == TypeUntilEndOfTurnKind && effect.Keyword is { Length: > 0 } type
                && !(added ?? types).Contains(type, StringComparer.OrdinalIgnoreCase))
                (added ??= [.. types]).Add(type);
        return added ?? types;
    }

    internal static IReadOnlyList<string> WithColors(CardInstance card, IReadOnlyList<string> colors)
    {
        if (card.Tags.Count == 0) return colors;
        List<string>? added = null;
        foreach (var tag in card.Tags)
            if (tag.StartsWith(ColorPrefix, StringComparison.Ordinal) && !colors.Contains(tag[ColorPrefix.Length..], StringComparer.OrdinalIgnoreCase))
                (added ??= [.. colors]).Add(tag[ColorPrefix.Length..]);
        return added ?? colors;
    }

    internal static void Retire(CardInstance card)
    {
        card.Tags.RemoveWhere(tag => tag.StartsWith(TypePrefix, StringComparison.Ordinal) || tag.StartsWith(ColorPrefix, StringComparison.Ordinal));
        card.TurnBound.RemoveAll(effect => effect.Kind == TypeUntilEndOfTurnKind);
    }
}

/// <summary>The target (put onto the battlefield by the instruction before) gains the colors and subtypes for as long as it stays.</summary>
internal sealed class AddCharacteristicsToTargetEffect(IReadOnlyList<string> colors, IReadOnlyList<string> types) : EffectComponent
{
    internal IReadOnlyList<string> Colors { get; } = colors;
    internal IReadOnlyList<string> Types { get; } = types;
    public override string Id => $"add-characteristics:{string.Join(',', Colors)}:{string.Join(',', Types)}";
    public override string Describe() => $"it is {string.Join(" and ", Colors).ToLowerInvariant()} {string.Join(' ', Types)} in addition to its other colors and types";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        foreach (var color in Colors) card.Tags.Add(AddedCharacteristics.ColorPrefix + color);
        foreach (var type in Types) card.Tags.Add(AddedCharacteristics.TypePrefix + type);
    }
}

/// <summary>"... becomes a Pirate in addition to its other types until end of turn" on the target permanent.</summary>
internal sealed class AddTypeToTargetUntilEndOfTurnEffect(string type) : EffectComponent
{
    internal string Type { get; } = type;
    public override string Id => "add-type-until-end-of-turn:" + Type;
    public override string Describe() => $"it becomes a {Type} in addition to its other types until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        card.TurnBound.Add(new TurnBoundEffect(AddedCharacteristics.TypeUntilEndOfTurnKind, Type, context.State.TurnNumber));
    }
}
