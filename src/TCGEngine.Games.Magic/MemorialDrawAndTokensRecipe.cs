// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class MemorialDrawAndTokensRecipe
{
    private const string Genius = "Memorial to Genius";
    private const string Glory = "Memorial to Glory";
    private const string Folly = "Memorial to Folly";
    private const string Unity = "Memorial to Unity";
    private const string SacrificeSuffix = ":memorial_sacrifice";
    private const string SoldierText = "Create two 1/1 white Soldier creature tokens.";
    internal static TokenDefinitionSpec Soldier { get; } = TokenDefinitionReader.Read(SoldierText)
        ?? throw new InvalidOperationException("The fixed Soldier token could not be read.");
    private static readonly string[] TapSymbols = ["{T}", "{t}", "{tap}"];
    private sealed record Program(MagicColors Mana, int Generic, string EffectText);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        [Genius] = new(MagicColors.Blue, 4, "Draw two cards."),
        [Glory] = new(MagicColors.White, 3, SoldierText),
        [Folly] = new(MagicColors.Black, 2, "Return target creature card from your graveyard to your hand."),
        [Unity] = new(MagicColors.Green, 2, "Look at the top five cards of your library. You may reveal a creature card from among them and put it into your hand. Then put the rest on the bottom of your library in a random order."),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string[]? ReadFields(string name, string oracle, Program program)
    {
        var fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 3 || !LandEntryRules.IsTappedClause(name, [MagicCardTypes.Land], fields[0])) return null;
        var color = program.Mana switch
        {
            MagicColors.Blue => "{U}", MagicColors.White => "{W}", MagicColors.Black => "{B}", MagicColors.Green => "{G}",
            _ => throw new InvalidOperationException("Unexpected Memorial mana color."),
        };
        if (!TapSymbols.Any(tap => fields[1] == $"{tap}: Add {color}.")) return null;
        var price = FormattableString.Invariant($"{{{program.Generic}}}{color}");
        // One native Dominaria row has a double space in the token instruction.
        var legacyEffect = name == Glory ? "Create two  1/1 white Soldier creature tokens." : program.EffectText;
        foreach (var tap in TapSymbols)
            foreach (var subject in new[] { name, "this land" })
            {
                var header = $"{price}, {tap}, Sacrifice {subject}: ";
                if (fields[2] == header + program.EffectText || fields[2] == header + legacyEffect) return fields;
            }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.ManaCost != string.Empty || card.Power != string.Empty || card.Toughness != string.Empty
            || card.Loyalty is not null || ReadFields(card.Name, card.OracleText, program) is not { } fields)
            return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaEffect(program.Mana)], fields[1], isManaAbility: true),
            new ActivatedAbility(card.Id + SacrificeSuffix, card.Name switch
                { Genius => "Draw two cards", Glory => "Create two Soldier tokens", Folly => "Return a creature card to your hand", _ => "Look for a creature among the top five cards" },
                [new MagicManaCost(new MagicMana.ManaCost(program.Generic, [program.Mana])), new TapCost(), new SacrificeCost(1)],
                card.Name == Folly ? [MagicTargets.CreatureInGraveyard] : [],
                [card.Name switch { Genius => new DrawCardsEffect(2), Glory => new CreateTokenEffect(Soldier.DefinitionId, 2),
                    Folly => new ReturnToHandEffect { ToController = true }, _ => new UnityLibraryChoiceEffect() }], fields[2]),
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.PrintedManaCost != string.Empty || card.ManaValue != 0 || card.ManaColors.Count != 0
            || card.Keywords.Count != 0 || card.Costs.Count != 0 || card.Stats.Power != 0 || card.Stats.Toughness != 0 || card.Stats.Extra.Count != 0
            || card.RulesText != card.OracleText || ReadFields(card.Name, card.OracleText, program) is not { } fields
            || MagicCardPool.StaticEffectsOf(card).Count != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.CostsEntryOf(card.Id).Count != 0 || pool.TargetsEntryOf(card.Id).Count != 0 || pool.SpellEntryOf(card.Id) is not null
            || pool.GetAbilities(card) is not [ActivatedAbility mana, ActivatedAbility sacrifice]) return false;
        return mana.Id == card.Id + ":tap_mana" && mana.Text == fields[1] && mana.IsManaAbility && mana.CanActivateOnSelf
            && mana.Activation.Count == 0 && mana.Targets.Count == 0 && mana.Costs is [TapCost]
            && mana.Effects is [AddManaEffect { Amount: 1 } gain] && gain.Color == program.Mana
            && sacrifice.Id == card.Id + SacrificeSuffix && sacrifice.Text == fields[2] && !sacrifice.IsManaAbility && sacrifice.CanActivateOnSelf
            && sacrifice.Activation.Count == 0 && (card.Name == Folly ? IsFollyActivation(sacrifice) : sacrifice.Targets.Count == 0)
            && sacrifice.Costs is [MagicManaCost cost, TapCost, SacrificeCost { Count: 1 }]
            && cost.Cost.Value == program.Generic && cost.Cost.Colors is [var color] && color == program.Mana
            && (card.Name switch
            {
                Genius => sacrifice.Effects is [DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null }],
                Glory => sacrifice.Effects is [CreateTokenEffect { Amount: StaticValue { Value: 2 }, Tapped: false,
                    CounterType: null, CounterAmount: null } effect] && effect.TokenDefinitionId == Soldier.DefinitionId
                    && pool.RuntimeTokenDefinitionOf(Soldier.DefinitionId) is not null,
                Folly => IsFollyActivation(sacrifice),
                Unity => UnityLibraryChoice.MatchesEntry(StackItemKind.ActivatedAbility, sacrifice),
                _ => false,
            });
    }

    internal static bool IsFollyActivation(ICardAbility ability) =>
        ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 }
        && ability.Id.StartsWith("memorial-to-folly|", StringComparison.Ordinal)
        && ability.Id.EndsWith(SacrificeSuffix, StringComparison.Ordinal)
        && ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.CreatureInGraveyard)
        && ability.Costs is [MagicManaCost cost, TapCost, SacrificeCost { Count: 1 }]
        && cost.Cost.Value == 2 && cost.Cost.Colors is [MagicColors.Black]
        && ability.Effects is [ReturnToHandEffect { ToController: true }];
}
