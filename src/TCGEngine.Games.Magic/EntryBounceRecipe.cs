// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class EntryBounceRecipe
{
    internal const string SunCe = "Sun Ce, Young Conquerer";
    private const string Suffix = ":entry_bounce";
    private static readonly (string Set, string Number)[] SunCePrintings = [("Masters Edition III", "52"), ("Portal Three Kingdoms", "55")];
    private sealed record Program(string Cost, string TypeLine, int Power, int Toughness, string Subject, bool Optional, string? Keyword = null)
    {
        internal string[] Keywords => Keyword is { } keyword ? [keyword] : [];
        internal string? KeywordField => Keyword switch
        {
            MagicKeywords.Flying => "Flying",
            MagicKeywords.Horsemanship => "Horsemanship (This creature can't be blocked except by creatures with horsemanship.)",
            _ => null,
        };
    }
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Angler Drake"] = new("{4}{U}{U}", "Creature - Drake", 4, 4, "creature", true, MagicKeywords.Flying),
        ["Aven Fogbringer"] = new("{3}{U}", "Creature - Bird Wizard", 2, 1, "land", false, MagicKeywords.Flying),
        ["Bigfin Bouncer"] = new("{3}{U}", "Creature - Shark Pirate", 3, 2, "creature an opponent controls", false),
        ["Dispersal Technician"] = new("{4}{U}", "Creature - Vedalken Artificer", 3, 2, "artifact", true),
        ["Exclusion Mage"] = new("{2}{U}", "Creature - Human Wizard", 2, 2, "creature an opponent controls", false),
        ["Glowing Anemone"] = new("{3}{U}", "Creature - Jellyfish Beast", 1, 3, "land", true),
        ["Iceridge Serpent"] = new("{4}{U}", "Creature - Serpent", 3, 3, "creature an opponent controls", false),
        ["Man-o'-War"] = new("{2}{U}", "Creature - Jellyfish", 2, 2, "creature", false),
        ["Mist Raven"] = new("{2}{U}{U}", "Creature - Bird", 2, 2, "creature", false, MagicKeywords.Flying),
        ["Riddlemaster Sphinx"] = new("{4}{U}{U}", "Creature - Sphinx", 5, 5, "creature an opponent controls", true, MagicKeywords.Flying),
        ["Separatist Voidmage"] = new("{3}{U}", "Creature - Human Wizard", 2, 2, "creature", true),
        ["Stern Proctor"] = new("{U}{U}", "Creature - Human Wizard", 1, 2, "artifact or enchantment", false),
        [SunCe] = new("{3}{U}{U}", "Legendary Creature - Human Soldier", 3, 3, "creature", true, MagicKeywords.Horsemanship),
        ["Surrakar Banisher"] = new("{4}{U}", "Creature - Surrakar", 3, 3, "tapped creature", true),
        ["Voidwielder"] = new("{4}{U}", "Creature - Human Wizard", 1, 4, "creature", true),
    };
    private static readonly IReadOnlyDictionary<string, EntryPermanentTargetSpec> Targets = Programs.Values.Select(program => program.Subject)
        .Distinct(StringComparer.Ordinal).ToDictionary(subject => subject, subject => new EntryPermanentTargetSpec(subject), StringComparer.Ordinal);
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static string SunCeId(string set) => XmageCard.Slug(SunCe) + "|" + XmageCard.Slug(set);
    private static bool MatchesPrinting(string name, string id, string set, string number) => name != SunCe
        || SunCePrintings.Contains((set, number)) && id == SunCeId(set);
    internal static bool IsCandidate(CardDefinition definition) => definition.OracleText
        .Split('$', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Any(field => new[] { $"When {definition.Name} enters the battlefield, ", $"When {definition.Name} enters, ", "When this creature enters, " }
            .Any(header => field.StartsWith(header + "return target ", StringComparison.Ordinal)
                || field.StartsWith(header + "you may return target ", StringComparison.Ordinal)));
    private static string[] Types(Program program)
    {
        var parts = program.TypeLine.Split(" - ", StringSplitOptions.None);
        return parts[0].Split(' ').Append(parts[1]).ToArray();
    }
    internal static MagicMana.ManaCost PriceOf(string name)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[name].Cost.Split(['{', '}'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, out var amount)) generic += amount;
            else colors.Add(symbol switch { "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
                "R" => MagicColors.Red, "G" => MagicColors.Green, _ => throw new InvalidOperationException("Invalid fixed entry-bounce price.") });
        return new MagicMana.ManaCost(generic, colors);
    }
    private static bool MatchesText(string name, string text, Program program, out string entry)
    {
        var fields = text.Split('$', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); entry = string.Empty;
        var keywordField = program.KeywordField;
        if (fields.Length != (keywordField is null ? 1 : 2) || keywordField is not null && fields[0] != keywordField) return false;
        entry = fields[^1]; var instruction = $", {(program.Optional ? "you may " : "")}return target {program.Subject} to its owner's hand.";
        return entry == $"When {name} enters the battlefield{instruction}" || entry == $"When {name} enters{instruction}"
            || entry == $"When this creature enters{instruction}";
    }
    private static bool Matches(CardDefinition definition, out Program program, out string entry)
    {
        entry = string.Empty;
        return Programs.TryGetValue(definition.Name, out program!) && definition.PrintedManaCost == program.Cost
            && MatchesPrinting(definition.Name, definition.Id, definition.SetCode, definition.CollectorNumber)
            && definition.Types.SequenceEqual(Types(program)) && definition.Stats.Power == program.Power
            && definition.Stats.Toughness == program.Toughness && definition.Stats.Extra.Count == 0
            && definition.Keywords.SequenceEqual(program.Keywords)
            && MatchesText(definition.Name, definition.OracleText, program, out entry);
    }
    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.ManaCost != program.Cost || !card.Types.SequenceEqual(Types(program))
            || !MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber)
            || card.Power != program.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || !MatchesText(card.Name, card.OracleText, program, out var text)) return null;
        IEffect effect = program.Optional ? new OptionalEntryBounceEffect() : new ReturnToHandEffect();
        var ability = new TriggeredAbility(card.Id + Suffix, "Return a permanent", TriggerType.OnEnterBattlefield,
            Array.Empty<ICost>(), new ITargetSpec[] { Targets[program.Subject] }, [effect], text);
        return new OracleInterpreter.Result([ability], Array.Empty<string>(), program.Keywords);
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition, out _, out _)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(price ?? PriceOf(definition.Name))],
            Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Matches(definition, out var program, out var text)
        && ability.Id == definition.Id + Suffix && ability.Text == text && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Conditions.Count == 0 && ability.Costs.Count == 0
        && ability.Targets.Count == 1 && ReferenceEquals(ability.Targets[0], Targets[program.Subject])
        && (program.Optional ? ability.Effects is [OptionalEntryBounceEffect] : ability.Effects is [ReturnToHandEffect { ToController: false }]);
    internal static bool IsTargetedBounce(TriggeredAbility ability) => ability.Targets is [EntryPermanentTargetSpec target]
        && Targets.Values.Any(spec => ReferenceEquals(spec, target))
        && ability.Effects is [OptionalEntryBounceEffect] or [ReturnToHandEffect { ToController: false }];
    internal static string? SunCeSource(ICardAbility ability) => ability is TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield,
        Targets: [var target], Effects: [OptionalEntryBounceEffect] } && ReferenceEquals(target, Targets["creature"])
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && SunCePrintings.Any(printing => ability.Id == SunCeId(printing.Set) + Suffix)
        ? ability.Id[..^Suffix.Length] : null;
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptEntryBounce(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && EntryBounceRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0 && spell.Effects.Count == 0 && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, EntryBounceRecipe.PriceOf(definition.Name).Value, EntryBounceRecipe.PriceOf(definition.Name).Colors);
}
