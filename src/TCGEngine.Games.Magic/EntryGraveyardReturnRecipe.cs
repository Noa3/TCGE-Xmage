// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class EntryGraveyardReturnRecipe
{
    private sealed record Program(string Cost, string Subtypes, int Power, int Toughness, string Subject, bool Optional,
        string? Keyword = null, (string Set, string Number)[]? Printings = null, bool Artifact = false)
    {
        internal string[] Types => Artifact ? [MagicCardTypes.Artifact, MagicCardTypes.Creature, Subtypes] : [MagicCardTypes.Creature, Subtypes];
        internal string[] Keywords => Keyword is { } keyword ? [keyword] : [];
        internal string? KeywordLine => Keyword is { } keyword ? char.ToUpperInvariant(keyword[0]) + keyword[1..] : null;
    }
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Anarchist"] = new("{4}{R}", "Human Wizard", 2, 2, "sorcery card", true),
        ["Archaeomancer"] = new("{2}{U}{U}", "Human Wizard", 1, 2, "instant or sorcery card", false),
        ["Archaeomender"] = new("{2}{U}", "Human Wizard", 2, 3, "artifact card", false),
        ["Ardent Elementalist"] = new("{3}{R}", "Human Shaman", 2, 1, "instant or sorcery card", false),
        ["Auramancer"] = new("{2}{W}", "Human Wizard", 2, 2, "enchantment card", true),
        ["Cadaver Imp"] = new("{1}{B}{B}", "Imp", 1, 1, "creature card", true, MagicKeywords.Flying,
            [("Duel Decks: Nissa vs. Ob Nixilis", "41"), ("Planechase 2012", "31"), ("Rise of the Eldrazi", "99"),
             ("Duel Decks: Zendikar vs. Eldrazi", "48"), ("Planechase Anthology", "31"), ("Jumpstart", "215"), ("Commander Masters", "141")]),
        ["Cartographer"] = new("{2}{G}", "Human", 2, 2, "land card", true,
            Printings: [("Exodus", "107"), ("Odyssey", "232")]),
        ["Elvish Regrower"] = new("{2}{G}{G}", "Elf Druid", 4, 3, "permanent card", false),
        ["Eternal Witness"] = new("{1}{G}{G}", "Human Shaman", 2, 1, "card", true),
        ["Golgari Findbroker"] = new("{B}{B}{G}{G}", "Elf Shaman", 3, 4, "permanent card", false),
        ["Gravedigger"] = new("{3}{B}", "Zombie", 2, 2, "creature card", true),
        ["Griffin Dreamfinder"] = new("{3}{W}{W}", "Griffin", 1, 4, "enchantment card", false, MagicKeywords.Flying,
            [("Born of the Gods", "16")]),
        ["Izzet Chronarch"] = new("{3}{U}{R}", "Human Wizard", 2, 2, "instant or sorcery card", false),
        ["Mnemonic Wall"] = new("{4}{U}", "Wall", 0, 4, "instant or sorcery card", true, MagicKeywords.Defender),
        ["Monk Idealist"] = new("{2}{W}", "Human Monk Cleric", 2, 2, "enchantment card", false),
        ["Salvager of Secrets"] = new("{3}{U}{U}", "Merfolk Wizard", 2, 2, "instant or sorcery card", false),
        ["Sanctum Gargoyle"] = new("{3}{W}", "Gargoyle", 2, 3, "artifact card", true, MagicKeywords.Flying,
            [("Archenemy", "5"), ("Modern Masters", "28"), ("Shards of Alara", "24"), ("Commander 2016", "76"),
             ("Double Masters", "29"), ("Commander 2021", "102"), ("Jumpstart 2022", "236")], Artifact: true),
        ["Scrivener"] = new("{4}{U}", "Human Wizard", 2, 2, "instant card", true),
        ["Stoic Builder"] = new("{2}{G}", "Human", 2, 3, "land card", true,
            Printings: [("Shadows over Innistrad", "231")]),
        ["Treasure Hunter"] = new("{2}{W}", "Human", 2, 2, "artifact card", true),
        ["Trusty Packbeast"] = new("{2}{W}", "Beast", 2, 3, "artifact card", false),
        ["Zealous Lorecaster"] = new("{5}{R}", "Giant Sorcerer", 4, 4, "instant or sorcery card", false),
    };
    private static readonly IReadOnlyDictionary<string, TargetSpec> Targets = Programs.Values.Select(program => program.Subject)
        .Distinct(StringComparer.Ordinal).ToDictionary(subject => subject, subject => new TargetSpec($"target {subject} in your graveyard",
            (state, chooser, id) => MagicTargets.CardInOwnGraveyard.IsLegalTarget(state, id, chooser)
                && MatchesSubject(state.Cards.GetDefinition(id), subject)), StringComparer.Ordinal);

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool MatchesPrinting(Program program, string name, string id, string set, string number) =>
        program.Printings is not { } printings || printings.Contains((set, number))
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set);
    internal static MagicMana.ManaCost PriceOf(string name)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[name].Cost.Split(new[] { '{', '}' }, StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, out var amount)) generic += amount;
            else colors.Add(symbol switch { "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black,
                "R" => MagicColors.Red, "G" => MagicColors.Green, _ => throw new InvalidOperationException("Invalid fixed entry-return price.") });
        return new MagicMana.ManaCost(generic, colors);
    }
    private static bool MatchesText(string name, string text, Program program, out string entryText)
    {
        var fields = text.Split('$', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        entryText = string.Empty;
        var keyword = program.KeywordLine;
        if (fields.Length != (keyword is null ? 1 : 2) || keyword is not null && fields[0] != keyword) return false;
        entryText = fields[^1];
        var instruction = $", {(program.Optional ? "you may " : "")}return target {program.Subject} from your graveyard to your hand.";
        return entryText == $"When {name} enters the battlefield{instruction}"
            || entryText == $"When {name} enters{instruction}"
            || entryText == $"When this creature enters{instruction}";
    }
    private static bool Matches(CardDefinition definition, out Program program, out string entryText)
    {
        entryText = string.Empty;
        if (!Programs.TryGetValue(definition.Name, out program!)) return false;
        return definition.PrintedManaCost == program.Cost && definition.Types.SequenceEqual(program.Types)
            && MatchesPrinting(program, definition.Name, definition.Id, definition.SetCode, definition.CollectorNumber)
            && definition.Stats.Power == program.Power && definition.Stats.Toughness == program.Toughness
            && definition.Keywords.SequenceEqual(program.Keywords)
            && MatchesText(definition.Name, definition.OracleText, program, out entryText);
    }
    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.ManaCost != program.Cost
            || !XmageLegacyOracleCorrections.ReadTypes(card, card.Types).SequenceEqual(program.Types)
            || !MatchesPrinting(program, card.Name, card.Id, card.SetName, card.CollectorNumber)
            || card.Power != program.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || !MatchesText(card.Name, card.OracleText, program, out var text)) return null;
        IEffect effect = program.Optional ? new OptionalEntryGraveyardReturnEffect() : new ReturnToHandEffect { ToController = true };
        var ability = new TriggeredAbility(card.Id + ":entry_return", "Return a card from your graveyard", TriggerType.OnEnterBattlefield,
            Array.Empty<ICost>(), new ITargetSpec[] { Targets[program.Subject] }, new[] { effect }, text);
        return new OracleInterpreter.Result(new ICardAbility[] { ability }, Array.Empty<string>(), program.Keywords);
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (!Matches(definition, out _, out _)) return null;
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            new ICost[] { new MagicManaCost(cost ?? PriceOf(definition.Name)) },
            Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText);
    }
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        Matches(definition, out var program, out var text) && ability.Id == definition.Id + ":entry_return"
        && ability.Text == text && ability.Trigger == TriggerType.OnEnterBattlefield && ability.NeedsOnBattlefield
        && ability.Conditions.Count == 0 && ability.Costs.Count == 0 && ability.Targets.Count == 1
        && ReferenceEquals(ability.Targets[0], Targets[program.Subject]) && ability.Effects.Count == 1
        && (program.Optional ? ability.Effects[0] is OptionalEntryGraveyardReturnEffect : ability.Effects[0] is ReturnToHandEffect { ToController: true });
    internal static bool IsTargetedReturn(TriggeredAbility ability) => ability.Targets.Count == 1
        && Targets.Values.Any(spec => ReferenceEquals(spec, ability.Targets[0]))
        && ability.Effects is [OptionalEntryGraveyardReturnEffect] or [ReturnToHandEffect { ToController: true }];
    internal static bool MatchesTargetDefinition(TriggeredAbility ability, CardDefinition definition) =>
        IsTargetedReturn(ability) && Targets.Any(pair => ReferenceEquals(pair.Value, ability.Targets[0]) && MatchesSubject(definition, pair.Key));
    private static bool MatchesSubject(CardDefinition definition, string subject) => subject switch
    {
        "card" => true,
        "creature card" => definition.HasType(MagicCardTypes.Creature),
        "land card" => definition.HasType(MagicCardTypes.Land),
        "artifact card" => definition.HasType(MagicCardTypes.Artifact),
        "enchantment card" => definition.HasType(MagicCardTypes.Enchantment),
        "instant card" => definition.HasType(MagicCardTypes.Instant),
        "sorcery card" => definition.HasType(MagicCardTypes.Sorcery),
        "instant or sorcery card" => definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery),
        "permanent card" => MagicCardTypes.IsPermanent(definition.Types),
        _ => false,
    };
}

internal sealed class OptionalEntryGraveyardReturnEffect : OptionalTargetedEntryEffect
{
    public override string Id => "optional_entry_graveyard_return";
    public override string Describe() => "you may return the targeted card to your hand";
    internal override TargetedEntryProtocol Protocol => TargetedEntryPrograms.Return;
    internal override IEffect AcceptedEffect => new ReturnToHandEffect { ToController = true };
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptEntryGraveyardReturn(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && EntryGraveyardReturnRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0 && spell.Effects.Count == 0
        && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, EntryGraveyardReturnRecipe.PriceOf(definition.Name).Value,
            EntryGraveyardReturnRecipe.PriceOf(definition.Name).Colors);
}
