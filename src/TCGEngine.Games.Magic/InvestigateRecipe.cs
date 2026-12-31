// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Literal complete Investigate producers using the predefined Clue dependency.</summary>
internal static class InvestigateRecipe
{
    private const string Reminder = "(Put a colorless Clue artifact token onto the battlefield with \"{2}, Sacrifice this artifact: Draw a card.\")";
    internal static TokenDefinitionSpec Clue { get; } = TokenDefinitionReader.Read("Create a Clue token.")
        ?? throw new InvalidOperationException("The predefined Clue descriptor could not be read.");

    internal static bool IsInstruction(string text)
    {
        var body = text.Trim();
        return body.Equals("Investigate.", StringComparison.OrdinalIgnoreCase)
            || body.Equals("Investigate. " + Reminder, StringComparison.OrdinalIgnoreCase)
            || body.Equals("Investigate. <i>" + Reminder + "</i>", StringComparison.OrdinalIgnoreCase);
    }
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Lands =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Ballroom"] = (MagicColors.White, MagicColors.Black), ["Billiard Room"] = (MagicColors.Black, MagicColors.Red),
            ["Conservatory"] = (MagicColors.Green, MagicColors.White), ["Dining Room"] = (MagicColors.Red, MagicColors.Green),
            ["Hall"] = (MagicColors.Red, MagicColors.White), ["Kitchen"] = (MagicColors.Green, MagicColors.Blue),
            ["Library"] = (MagicColors.Blue, MagicColors.Red), ["Lounge"] = (MagicColors.Black, MagicColors.Green),
            ["Secret Passage"] = (MagicColors.Blue, MagicColors.Black), ["Study"] = (MagicColors.White, MagicColors.Blue),
        };
    internal static bool Knows(string name) => name == "Magnifying Glass" || Lands.ContainsKey(name);
    private static bool MatchesLandText(string name, string text)
    {
        if (!Lands.TryGetValue(name, out var colors)) return false;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        return fields.Length == 3 && fields[0] == name + " enters the battlefield tapped."
            && fields[1] == $"{{T}}: Add {{{colors.First.Letter()}}} or {{{colors.Second.Letter()}}}."
            && fields[2] == "{4}, {T}: Investigate.";
    }
    private static bool MatchesLand(CardDefinition definition) => definition.PrintedManaCost == string.Empty
        && definition.Types.SequenceEqual(new[] { MagicCardTypes.Land }) && definition.Stats.Power == 0
        && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0 && definition.Keywords.Count == 0
        && MatchesLandText(definition.Name, definition.OracleText);
    private static OracleInterpreter.Result ReadLand(XmageCard card)
    {
        if (card.ManaCost != string.Empty || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land })
            || card.Power != string.Empty || card.Toughness != string.Empty || !MatchesLandText(card.Name, card.OracleText))
            return new OracleInterpreter.Result(Array.Empty<ICardAbility>(), new[] { card.OracleText }, Array.Empty<string>());
        var colors = Lands[card.Name]; var fields = card.OracleText.Split('$', StringSplitOptions.TrimEntries);
        return new OracleInterpreter.Result(new ICardAbility[]
        {
            // Preserve the existing native dual-mana identity while adding the missing complete program.
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], Array.Empty<ITargetSpec>(),
                [new AddManaOfEitherEffect(colors.First, colors.Second)], fields[1], isManaAbility: true),
            new ActivatedAbility(card.Id + ":investigate", "Investigate", [new ResourceCost("mana", 4), new TapCost()],
                Array.Empty<ITargetSpec>(), [new CreateTokenEffect(Clue.DefinitionId)], fields[2])
        }, Array.Empty<string>(), Array.Empty<string>());
    }
    internal static bool SupportsLand(MagicCardPool pool, CardDefinition definition) => MatchesLand(definition)
        && pool.GetAbilities(definition) is [ActivatedAbility mana, ActivatedAbility create]
        && mana.Id == definition.Id + ":tap_mana" && mana.IsManaAbility && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Costs is [TapCost] && mana.Effects is [AddManaOfEitherEffect dual]
        && dual.First == Lands[definition.Name].First && dual.Second == Lands[definition.Name].Second
        && create.Id == definition.Id + ":investigate" && !create.IsManaAbility && create.Targets.Count == 0 && create.Activation.Count == 0
        && create.Costs is [ResourceCost { ResourceType: "mana", Amount: 4 }, TapCost]
        && create.Effects is [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null,
            CounterAmount: null } token] && token.TokenDefinitionId == Clue.DefinitionId;
    private static bool MatchesText(string text)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        return fields.Length == 2 && fields[0] == "{T}: Add {C}." && fields[1].StartsWith("{4}, {T}: ", StringComparison.Ordinal)
            && IsInstruction(fields[1]["{4}, {T}: ".Length..]);
    }
    private static bool Matches(CardDefinition definition) => definition.Name == "Magnifying Glass"
        && definition.PrintedManaCost == "{3}" && definition.Types.SequenceEqual(new[] { MagicCardTypes.Artifact })
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.OracleText);

    internal static OracleInterpreter.Result? Read(XmageCard card)
    {
        if (Lands.ContainsKey(card.Name)) return ReadLand(card);
        if (!Knows(card.Name)) return null;
        if (card.ManaCost != "{3}" || !card.Types.SequenceEqual(new[] { MagicCardTypes.Artifact })
            || card.Power != string.Empty || card.Toughness != string.Empty || !MatchesText(card.OracleText))
            return new OracleInterpreter.Result(Array.Empty<ICardAbility>(), new[] { card.OracleText }, Array.Empty<string>());
        return new OracleInterpreter.Result(new ICardAbility[]
        {
            new ActivatedAbility(card.Id + ":activated0", "Add {C}", [new TapCost()], Array.Empty<ITargetSpec>(),
                [new AddManaEffect(MagicColors.Colorless)], "{T}: Add {C}.", isManaAbility: true),
            new ActivatedAbility(card.Id + ":activated1", "Investigate", [new ResourceCost("mana", 4), new TapCost()],
                Array.Empty<ITargetSpec>(), [new CreateTokenEffect(Clue.DefinitionId)], "{4}, {T}: Investigate.")
        }, Array.Empty<string>(), Array.Empty<string>());
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast Magnifying Glass",
            [new MagicManaCost(price ?? new MagicMana.ManaCost(3, Array.Empty<MagicColors>()))],
            Array.Empty<ITargetSpec>(), Array.Empty<IEffect>(), definition.OracleText) : null;

    internal static bool NeedsClue(CardDefinition definition) => Matches(definition) || MatchesLand(definition);

    internal static bool Supports(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.GetAbilities(definition) is [ActivatedAbility mana, ActivatedAbility create]
        && mana.Id == definition.Id + ":activated0" && mana.IsManaAbility && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Costs is [TapCost] && mana.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
        && create.Id == definition.Id + ":activated1" && !create.IsManaAbility && create.Targets.Count == 0 && create.Activation.Count == 0
        && create.Costs is [ResourceCost { ResourceType: "mana", Amount: 4 }, TapCost]
        && create.Effects is [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null,
            CounterAmount: null } token] && token.TokenDefinitionId == Clue.DefinitionId;
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptInvestigate(MagicCardPool pool, CardDefinition definition) =>
        InvestigateRecipe.SupportsLand(pool, definition) && pool.GetTargetSpecs(definition).Count == 0
            && MagicCardPool.StaticEffectsOf(definition).Count == 0
        || InvestigateRecipe.Supports(pool, definition)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0
        && spell.Effects.Count == 0 && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, 3, Array.Empty<MagicColors>());
}
