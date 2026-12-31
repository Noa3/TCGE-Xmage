// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SelfSacrificeLandDestructionRecipe
{
    private const string DestroySuffix = ":sacrifice_destroy_land";
    private static readonly BattlefieldLandTargetSpec AnyLand = new();
    private static readonly TargetSpec NonbasicLand = new("target nonbasic land", (state, id) =>
        AnyLand.IsLegalTarget(state, id) && !MagicBasicLands.Is(state.Cards.GetDefinition(id)));
    private static readonly TargetSpec NonbasicLandOpponentControls = new("target nonbasic land an opponent controls",
        (state, chooser, id) => AnyLand.IsLegalTarget(state, id) && !MagicBasicLands.Is(state.Cards.GetDefinition(id))
            && state.Cards.Get(id).Controller != chooser);

    private static readonly ICondition OpponentHasFourLands = new PredicateCondition("an opponent controls four or more lands", context =>
        context.Runtime.OpponentsOf(context.Controller).Any(player =>
            MagicRules.CountCurrentLands(context.State, player, basicLandType: null) >= 4));

    private sealed record Program(bool Tapped, MagicColors Color, string Price, ITargetSpec Target, bool NeedsOpponentLands = false, bool EachPlayerSearches = false);

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Strip Mine"] = new(false, MagicColors.Colorless, "", AnyLand),
        ["Wasteland"] = new(false, MagicColors.Colorless, "", NonbasicLand),
        ["Encroaching Wastes"] = new(false, MagicColors.Colorless, "{4}", NonbasicLand),
        ["Memorial to War"] = new(true, MagicColors.Red, "{4}{R}", AnyLand),
        ["Tectonic Edge"] = new(false, MagicColors.Colorless, "{1}", NonbasicLand, NeedsOpponentLands: true),
        ["Field of Ruin"] = new(false, MagicColors.Colorless, "{2}", NonbasicLandOpponentControls, EachPlayerSearches: true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string[]? ReadFields(string name, string text, Program program)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var offset = program.Tapped ? 1 : 0;
        if (fields.Length != offset + 2 || program.Tapped && !LandEntryRules.IsTappedClause(name, [MagicCardTypes.Land], fields[0]))
            return null;
        var output = program.Color == MagicColors.Red ? "{R}" : "{C}";
        if (!new[] { "{T}", "{tap}", "{t}" }.Any(tap => fields[offset] == $"{tap}: Add {output}."))
            return null;
        var price = program.Price.Length == 0 ? "" : program.Price + ", ";
        var body = program.EachPlayerSearches
            ? ": Destroy target nonbasic land an opponent controls. Each player searches their library for a basic land card, puts it onto the battlefield, then shuffles their library."
            : ": Destroy " + program.Target.Describe() + ".";
        var destruction = fields[offset + 1];
        if (program.NeedsOpponentLands)
        {
            const string legacy = " Activate this ability only if an opponent controls four or more lands.";
            const string current = " Activate only if an opponent controls four or more lands.";
            if (destruction.EndsWith(legacy, StringComparison.Ordinal)) destruction = destruction[..^legacy.Length];
            else if (destruction.EndsWith(current, StringComparison.Ordinal)) destruction = destruction[..^current.Length];
            else return null;
        }
        foreach (var tap in new[] { "{T}", "{tap}", "{t}" })
        {
            if (destruction == $"{price}{tap}, Sacrifice {name}{body}"
                || destruction == $"{price}{tap}, Sacrifice this land{body}")
                return fields;
        }
        // Newer printings shorten the search sentence to "...then shuffles."
        if (program.EachPlayerSearches)
        {
            var shortBody = ": Destroy target nonbasic land an opponent controls. Each player searches their library for a basic land card, puts it onto the battlefield, then shuffles.";
            foreach (var tap in new[] { "{T}", "{tap}", "{t}" })
            {
                if (destruction == $"{price}{tap}, Sacrifice {name}{shortBody}"
                    || destruction == $"{price}{tap}, Sacrifice this land{shortBody}")
                    return fields;
            }
        }
        return null;
    }

    private static ICost[] DestructionCosts(Program program) => program.Price switch
    {
        "{1}" => [new ResourceCost(MagicResources.Mana, 1), new TapCost(), new SacrificeCost(1)],
        "{2}" => [new ResourceCost(MagicResources.Mana, 2), new TapCost(), new SacrificeCost(1)],
        "{4}" => [new ResourceCost(MagicResources.Mana, 4), new TapCost(), new SacrificeCost(1)],
        "{4}{R}" => [new MagicManaCost(new MagicMana.ManaCost(4, [MagicColors.Red])), new TapCost(), new SacrificeCost(1)],
        _ => [new TapCost(), new SacrificeCost(1)],
    };

    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.ManaCost != string.Empty || card.Power != string.Empty || card.Toughness != string.Empty
            || card.Loyalty is not null || ReadFields(card.Name, text, program) is not { } fields)
            return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaEffect(program.Color)], fields[^2], isManaAbility: true),
            new ActivatedAbility(card.Id + DestroySuffix, "Destroy " + program.Target.Describe(), DestructionCosts(program),
                [program.Target],
                program.EachPlayerSearches ? [new DestroyEffect(), new FieldOfRuinEffect()] : [new DestroyEffect()],
                fields[^1], activation: program.NeedsOpponentLands ? [OpponentHasFourLands] : []),
        ], [], []);
    }

    private static bool MatchesCosts(IReadOnlyList<ICost> costs, Program program) => program.Price switch
    {
        "{1}" => costs is [ResourceCost { ResourceType: MagicResources.Mana, Amount: 1 }, TapCost, SacrificeCost { Count: 1 }],
        "{2}" => costs is [ResourceCost { ResourceType: MagicResources.Mana, Amount: 2 }, TapCost, SacrificeCost { Count: 1 }],
        "{4}" => costs is [ResourceCost { ResourceType: MagicResources.Mana, Amount: 4 }, TapCost, SacrificeCost { Count: 1 }],
        "{4}{R}" => costs is [MagicManaCost { Cost: { Value: 4, Colors: [MagicColors.Red] } }, TapCost, SacrificeCost { Count: 1 }],
        _ => costs is [TapCost, SacrificeCost { Count: 1 }],
    };

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.PrintedManaCost != string.Empty || card.ManaValue != 0 || card.ManaColors.Count != 0
            || card.Costs.Count != 0 || card.Keywords.Count != 0
            || card.Stats.Power != 0 || card.Stats.Toughness != 0 || card.Stats.Extra.Count != 0
            || card.RulesText != card.OracleText || ReadFields(card.Name, card.OracleText, program) is not { } fields
            || MagicCardPool.StaticEffectsOf(card).Count != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.CostsEntryOf(card.Id).Count != 0 || pool.TargetsEntryOf(card.Id).Count != 0 || pool.SpellEntryOf(card.Id) is not null
            || pool.GetAbilities(card) is not [ActivatedAbility mana, ActivatedAbility destroy]) return false;
        return mana.Id == card.Id + ":tap_mana" && mana.Text == fields[^2] && mana.IsManaAbility && mana.CanActivateOnSelf
            && mana.Activation.Count == 0 && mana.Targets.Count == 0 && mana.Costs is [TapCost]
            && mana.Effects is [AddManaEffect { Amount: 1 } gain] && gain.Color == program.Color
            && destroy.Id == card.Id + DestroySuffix && destroy.Text == fields[^1] && !destroy.IsManaAbility && destroy.CanActivateOnSelf
            && (program.NeedsOpponentLands ? destroy.Activation is [var condition] && ReferenceEquals(condition, OpponentHasFourLands)
                : destroy.Activation.Count == 0)
            && destroy.Targets is [var target] && ReferenceEquals(target, program.Target)
            && (program.EachPlayerSearches
                ? destroy.Effects is [DestroyEffect { NoRegeneration: false }, FieldOfRuinEffect]
                : destroy.Effects is [DestroyEffect { NoRegeneration: false }])
            && MatchesCosts(destroy.Costs, program);
    }
}
