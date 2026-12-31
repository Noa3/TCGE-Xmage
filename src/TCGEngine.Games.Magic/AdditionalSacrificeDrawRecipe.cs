// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete fixed sacrifice casting costs, draws and bounded predefined token tails.</summary>
internal static class AdditionalSacrificeDrawRecipe
{
    private const string Offering = "Fanatical Offering";
    private const string OfferingSet = "The Lost Caverns of Ixalan";
    private const string OfferingId = "fanatical-offering|the-lost-caverns-of-ixalan";
    private enum TokenTail { None, Treasure, Map }
    private sealed record Program(string Cost, string Type, int Generic, MagicColors Color, int Sacrifices, int Draws, bool Named, bool Spell,
        bool ArtifactOrCreature = false, TokenTail Tail = TokenTail.None);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Altar's Reap"] = new("{1}{B}", MagicCardTypes.Instant, 1, MagicColors.Black, 1, 2, true, false),
        ["Village Rites"] = new("{B}", MagicCardTypes.Instant, 0, MagicColors.Black, 1, 2, false, true),
        ["Corrupted Conviction"] = new("{B}", MagicCardTypes.Instant, 0, MagicColors.Black, 1, 2, false, true),
        ["Skulltap"] = new("{1}{B}", MagicCardTypes.Sorcery, 1, MagicColors.Black, 1, 2, true, false),
        ["Blood Divination"] = new("{3}{B}", MagicCardTypes.Sorcery, 3, MagicColors.Black, 1, 3, false, true),
        ["Vivisection"] = new("{3}{U}", MagicCardTypes.Sorcery, 3, MagicColors.Blue, 1, 3, true, true),
        ["Bankrupt in Blood"] = new("{1}{B}", MagicCardTypes.Sorcery, 1, MagicColors.Black, 2, 3, false, true),
        ["Costly Plunder"] = new("{1}{B}", MagicCardTypes.Instant, 1, MagicColors.Black, 1, 2, true, true, ArtifactOrCreature: true),
        ["Deadly Dispute"] = new("{1}{B}", MagicCardTypes.Instant, 1, MagicColors.Black, 1, 2, false, true, ArtifactOrCreature: true, Tail: TokenTail.Treasure),
        [Offering] = new("{1}{B}", MagicCardTypes.Instant, 1, MagicColors.Black, 1, 2, false, true, ArtifactOrCreature: true, Tail: TokenTail.Map),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool AcceptsSacrificeTypes(string name, IReadOnlyList<string> types) => Programs.TryGetValue(name, out var program)
        && (types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
            || program.ArtifactOrCreature && types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase));
    internal static MagicMana.ManaCost PriceOf(string name) => new(Programs[name].Generic, [Programs[name].Color]);
    private static bool MatchesText(string name, string text, Program program)
    {
        foreach (var subject in new[] { program.Named ? name : null, program.Spell ? "this spell" : null })
        {
            if (subject is null) continue;
            var cost = "As an additional cost to cast " + subject + (program.ArtifactOrCreature ? ", sacrifice an artifact or creature."
                : program.Sacrifices == 2 ? ", sacrifice two creatures." : ", sacrifice a creature.");
            var draw = program.Tail switch
            {
                TokenTail.Map => "Draw two cards and create a Map token.",
                TokenTail.Treasure => "Draw two cards and create a Treasure token.",
                _ => program.Draws == 3 ? "Draw three cards." : "Draw two cards.",
            };
            if (text == cost + "$" + draw || text == cost + " " + draw) return true;
        }
        return false;
    }
    private static bool MatchesPrinting(Program program, string id, string set, string number) => program.Tail != TokenTail.Map
        || id == OfferingId && set == OfferingSet && number == "105";

    private static bool Matches(CardDefinition definition, out Program program) => Programs.TryGetValue(definition.Name, out program!)
        && MatchesPrinting(program, definition.Id, definition.SetCode, definition.CollectorNumber)
        && definition.PrintedManaCost == program.Cost && definition.Types.SequenceEqual(new[] { program.Type })
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.Name, definition.OracleText, program);
    internal static OracleInterpreter.Result ReadOracle(XmageCard card, string text)
    {
        var accepted = Programs.TryGetValue(card.Name, out var program) && card.ManaCost == program.Cost
            && MatchesPrinting(program, card.Id, card.SetName, card.CollectorNumber)
            && card.Types.SequenceEqual(new[] { program.Type }) && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness)
            && MatchesText(card.Name, text, program);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost) => Matches(definition, out var program)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(cost ?? PriceOf(definition.Name)), new SacrificeCost(program.Sacrifices)], [],
            Effects(program), definition.OracleText) : null;

    private static IEffect[] Effects(Program program) => program.Tail switch
    {
        TokenTail.Map => [new DrawCardsEffect(program.Draws), new CreateTokenEffect(MapTokenRecipe.Token.DefinitionId)],
        TokenTail.Treasure => [new DrawCardsEffect(program.Draws), new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId)],
        _ => [new DrawCardsEffect(program.Draws)],
    };

    internal static bool CreatesMap(CardDefinition definition) => Matches(definition, out var program) && program.Tail == TokenTail.Map;

    internal static bool IsDrawMapProgram(ICardAbility ability) => ability is ActivatedAbility
        { IsManaAbility: false, Activation.Count: 0, Costs: [MagicManaCost mana, SacrificeCost { Count: 1 }], Targets.Count: 0,
            Effects: [DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null }, var map] }
        && ability.Id == OfferingId + ":spell" && MatchesText(Offering, ability.Text, Programs[Offering])
        && mana.Cost.Value == Programs[Offering].Generic && mana.Cost.Colors.SequenceEqual([MagicColors.Black])
        && IsSingleMapEffect(map);

    private static bool IsSingleMapEffect(IEffect effect) => effect is CreateTokenEffect
        { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null } token
        && token.TokenDefinitionId == MapTokenRecipe.Token.DefinitionId;

    internal static bool Supports(CardDefinition definition, ActivatedAbility spell)
    {
        if (!Matches(definition, out var program) || spell.Id != definition.Id + ":spell" || spell.Text != definition.OracleText
            || spell.IsManaAbility || spell.Activation.Count != 0 || spell.Targets.Count != 0
            || spell.Costs is not [MagicManaCost mana, SacrificeCost sacrifice] || sacrifice.Count != program.Sacrifices
            || spell.Effects.Count != (program.Tail == TokenTail.None ? 1 : 2)
            || spell.Effects[0] is not DrawCardsEffect { Value: StaticValue draw, Who: null } || draw.Value != program.Draws
            || program.Tail == TokenTail.Treasure && !TreasureSpellRecipe.IsSingleTreasureEffect(spell.Effects[1])
            || program.Tail == TokenTail.Map && !IsDrawMapProgram(spell)) return false;
        var price = PriceOf(definition.Name); return mana.Cost.Value == price.Value && mana.Cost.Colors.SequenceEqual(price.Colors);
    }
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptAdditionalSacrificeDraw(MagicCardPool pool, CardDefinition definition)
    {
        if (pool.GetAbilities(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || !AdditionalSacrificeDrawRecipe.Supports(definition, spell)) return false;
        var expected = AdditionalSacrificeDrawRecipe.PriceOf(definition.Name); var live = pool.GetManaCost(definition);
        return live.Value == expected.Value && live.Colors.SequenceEqual(expected.Colors)
            && pool.CostsEntryOf(definition.Id) is [MagicManaCost legacy]
            && legacy.Cost.Value == Math.Max(0, expected.Value - expected.Colors.Count) && legacy.Cost.Colors.SequenceEqual(expected.Colors);
    }
}
