// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete fixed normal-layout spells with an unconditional single-Treasure tail.</summary>
internal static class TreasureSpellRecipe
{
    private enum Kind { FirstStrike, Bounce, Draw, ArtifactEnchantment, CreaturePlaneswalker, Damage }
    private sealed record Program(string Cost, string Type, string Prefix, Kind Kind);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Ancestors' Aid"] = new("{1}{R}", MagicCardTypes.Instant, "Target creature gets +2/+0 and gains first strike until end of turn.", Kind.FirstStrike),
        ["Sudden Breakthrough"] = new("{1}{R}", MagicCardTypes.Instant, "Target creature gets +2/+0 and gains first strike until end of turn.", Kind.FirstStrike),
        ["Depths of Desire"] = new("{2}{U}", MagicCardTypes.Instant, "Return target creature to its owner's hand.", Kind.Bounce),
        ["Pirate's Prize"] = new("{3}{U}", MagicCardTypes.Sorcery, "Draw two cards.", Kind.Draw),
        ["Crack Open"] = new("{2}{G}", MagicCardTypes.Sorcery, "Destroy target artifact or enchantment.", Kind.ArtifactEnchantment),
        ["Grim Bounty"] = new("{2}{B}{B}", MagicCardTypes.Sorcery, "Destroy target creature or planeswalker.", Kind.CreaturePlaneswalker),
        ["Improvised Weaponry"] = new("{2}{R}", MagicCardTypes.Sorcery, "Improvised Weaponry deals 2 damage to any target.", Kind.Damage),
    };
    internal static readonly TokenDefinitionSpec Treasure = TokenDefinitionReader.Read("Create a Treasure token.")
        ?? throw new InvalidOperationException("The predefined Treasure descriptor is unavailable.");
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static bool MatchesText(string text, Program program)
    {
        foreach (var separator in new[] { " ", "$" })
        {
            var prefix = program.Prefix + separator;
            if (!text.StartsWith(prefix, StringComparison.Ordinal)) continue;
            var tail = text[prefix.Length..];
            if (tail == "Create a Treasure token.") return true;
            // These are complete historical descriptions, not permission to ignore quoted abilities.
            var artifact = program.Kind == Kind.Draw ? " artifact" : string.Empty;
            if (program.Kind is Kind.Bounce or Kind.Draw && tail.Equals(
                $"Create a colorless Treasure{artifact} token with \"{{t}}, Sacrifice this artifact: Add one mana of any color.\"", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
    private static bool Matches(CardDefinition definition, out Program program) => Programs.TryGetValue(definition.Name, out program!)
        && definition.PrintedManaCost == program.Cost && definition.Types.SequenceEqual(new[] { program.Type })
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.OracleText, program);
    internal static bool CreatesPredefinedTreasure(CardDefinition definition) => Matches(definition, out _);
    internal static bool IsSingleTreasureEffect(IEffect? effect) =>
        effect is CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null } token
        && token.TokenDefinitionId == Treasure.DefinitionId;
    internal static MagicMana.ManaCost PriceOf(string name)
    {
        var generic = 0; var colors = new List<MagicColors>();
        foreach (var symbol in Programs[name].Cost.Split(['{', '}'], StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(symbol, out var value)) generic += value;
            else colors.Add(symbol switch { "U" => MagicColors.Blue, "B" => MagicColors.Black, "R" => MagicColors.Red,
                "G" => MagicColors.Green, _ => throw new InvalidOperationException("Invalid fixed Treasure spell price.") });
        return new MagicMana.ManaCost(generic, colors);
    }
    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var accepted = Programs.TryGetValue(card.Name, out var program) && card.ManaCost == program.Cost
            && card.Types.SequenceEqual(new[] { program.Type }) && string.IsNullOrEmpty(card.Power)
            && string.IsNullOrEmpty(card.Toughness) && MatchesText(card.OracleText, program);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }
    private static string TargetLabel(Kind kind) => kind switch
    {
        Kind.ArtifactEnchantment => "target artifact or enchantment",
        Kind.CreaturePlaneswalker => "target creature or planeswalker",
        _ => "target creature",
    };
    private static IReadOnlyList<ITargetSpec> Targets(Kind kind)
    {
        if (kind == Kind.Draw) return [];
        if (kind == Kind.Damage) return [new DamageTargetSpec()];
        return [new TargetSpec(TargetLabel(kind), (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield) return false;
            if (card.IsFaceDown) return kind != Kind.ArtifactEnchantment;
            var definition = state.Cards.GetDefinition(id);
            var isCreature = MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);
            return kind switch
            {
                Kind.ArtifactEnchantment => definition.HasType(MagicCardTypes.Artifact) || definition.HasType(MagicCardTypes.Enchantment),
                Kind.CreaturePlaneswalker => isCreature || definition.HasType(MagicCardTypes.Planeswalker),
                _ => isCreature,
            };
        })];
    }
    private static IReadOnlyList<IEffect> Effects(Kind kind)
    {
        var token = new CreateTokenEffect(Treasure.DefinitionId, 1);
        return kind switch
        {
            Kind.FirstStrike => [new ModifyStatsEffect(2, 0, "until end of turn"),
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.FirstStrike), token],
            Kind.Bounce => [new ReturnToHandEffect(), token],
            Kind.Draw => [new DrawCardsEffect(2), token],
            Kind.ArtifactEnchantment or Kind.CreaturePlaneswalker => [new DestroyEffect(), token],
            Kind.Damage => [new DamageTargetEffect(2), token],
            _ => throw new InvalidOperationException("Unknown Treasure spell instruction."),
        };
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost) => Matches(definition, out var program)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(cost ?? PriceOf(definition.Name))], Targets(program.Kind), Effects(program.Kind), definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, ActivatedAbility spell)
    {
        if (!Matches(definition, out var program) || spell.Id != definition.Id + ":spell" || spell.Text != definition.OracleText
            || spell.IsManaAbility || spell.Activation.Count != 0 || spell.Costs is not [MagicManaCost mana]) return false;
        var price = PriceOf(definition.Name);
        if (mana.Cost.Value != price.Value || !mana.Cost.Colors.SequenceEqual(price.Colors)) return false;
        if (program.Kind == Kind.Draw ? spell.Targets.Count != 0 : spell.Targets.Count != 1) return false;
        if (program.Kind == Kind.Damage)
        {
            if (spell.Targets is not [DamageTargetSpec { CreaturesOnly: false }]) return false;
        }
        else if (program.Kind != Kind.Draw && (spell.Targets[0] is not TargetSpec { Count: 1 } || spell.Targets[0].Describe() != TargetLabel(program.Kind))) return false;
        if (!IsSingleTreasureEffect(spell.Effects.LastOrDefault())) return false;
        return program.Kind switch
        {
            Kind.FirstStrike => spell.Effects is [ModifyStatsEffect { Power: 2, Toughness: 0, DurationText: "until end of turn" },
                GrantKeywordUntilEndOfTurnEffect { Subject: KeywordGrantSubject.Target, TargetSlot: 0 } grant, CreateTokenEffect]
                && grant.Keywords.SequenceEqual(new[] { MagicKeywords.FirstStrike }),
            Kind.Bounce => spell.Effects is [ReturnToHandEffect { ToController: false }, CreateTokenEffect],
            Kind.Draw => spell.Effects is [DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null }, CreateTokenEffect],
            Kind.ArtifactEnchantment or Kind.CreaturePlaneswalker => spell.Effects is [DestroyEffect { NoRegeneration: false }, CreateTokenEffect],
            Kind.Damage => spell.Effects is [DamageTargetEffect { Amount: StaticValue { Value: 2 }, Preventable: true, SourceName: "{this}" }, CreateTokenEffect],
            _ => false,
        };
    }
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptTreasureSpell(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && TreasureSpellRecipe.Supports(definition, spell)
        && pool.GetTargetSpecs(definition).SequenceEqual(spell.Targets)
        && PriceMatches(pool, definition, spell, TreasureSpellRecipe.PriceOf(definition.Name).Value, TreasureSpellRecipe.PriceOf(definition.Name).Colors);
}
