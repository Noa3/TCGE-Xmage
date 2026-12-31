// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Verified lands with a separate mana ability and a paid Surveil 1 activation.</summary>
internal static class ActivatedSurveilLandRecipe
{
    internal const string SurveilSuffix = ":land_surveil";
    private const string Tapped = "This land enters tapped.";

    private sealed record Program(MagicColors First, MagicColors? Second, bool EntersTapped, MagicMana.ManaCost Price, string SurveilText)
    {
        internal string ManaText => Second is { } color
            ? $"{{T}}: Add {{{First.Letter()}}} or {{{color.Letter()}}}." : $"{{T}}: Add {{{First.Letter()}}}.";

        internal bool MatchesManaEffect(IReadOnlyList<IEffect> effects) => Second is { } color
            ? effects is [AddManaOfEitherEffect either] && either.First == First && either.Second == color
            : effects is [AddManaEffect { Amount: 1 } mana] && mana.Color == First;

        internal bool MatchesSurveilCost(ICardAbility ability) => ability.Text == SurveilText
            && ability.Costs is [MagicManaCost cost, TapCost] && cost.Cost.Value == Price.Value
            && cost.Cost.Colors.SequenceEqual(Price.Colors);
    }

    private static Program Dual(MagicColors first, MagicColors second, bool coloredCost) => coloredCost
        ? new(first, second, true, new(2, Array.AsReadOnly(new[] { first, second })), $"{{2}}{{{first.Letter()}}}{{{second.Letter()}}}, {{T}}: Surveil 1.")
        : new(first, second, true, new(4, []), "{4}, {T}: Surveil 1.");

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Ominous Asylum"] = Dual(MagicColors.Black, MagicColors.Red, coloredCost: false),
        ["Savage Mansion"] = Dual(MagicColors.Red, MagicColors.Green, coloredCost: false),
        ["Sinister Hideout"] = Dual(MagicColors.Blue, MagicColors.Black, coloredCost: false),
        ["Suburban Sanctuary"] = Dual(MagicColors.Green, MagicColors.White, coloredCost: false),
        ["University Campus"] = Dual(MagicColors.White, MagicColors.Blue, coloredCost: false),
        ["Tocasia's Dig Site"] = new(MagicColors.Colorless, null, false, new(3, []), "{3}, {T}: Surveil 1."),
        ["Fields of Strife"] = Dual(MagicColors.Red, MagicColors.White, coloredCost: true),
        ["Forum of Amity"] = Dual(MagicColors.White, MagicColors.Black, coloredCost: true),
        ["Paradox Gardens"] = Dual(MagicColors.Green, MagicColors.Blue, coloredCost: true),
        ["Spectacle Summit"] = Dual(MagicColors.Blue, MagicColors.Red, coloredCost: true),
        ["Titan's Grave"] = Dual(MagicColors.Black, MagicColors.Green, coloredCost: true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(string name, IReadOnlyList<string> types, string text)
    {
        if (types is not [MagicCardTypes.Land] || !Programs.TryGetValue(name, out var program)) return null;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        return (program.EntersTapped && fields is [Tapped, var mana, var surveil] && mana == program.ManaText && surveil == program.SurveilText
            || !program.EntersTapped && fields is [var fixedMana, var paid] && fixedMana == program.ManaText && paid == program.SurveilText)
            ? program : null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || Match(card.Name, card.Types, card.OracleText) is not { } program)
            return new([], [card.OracleText], []);
        IEffect production = program.Second is { } second ? new AddManaOfEitherEffect(program.First, second) : new AddManaEffect(program.First);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [production], program.ManaText, isManaAbility: true),
            new ActivatedAbility(card.Id + SurveilSuffix, "Surveil 1", [new MagicManaCost(program.Price), new TapCost()], [],
                [new SurveilOneEffect(SurveilOneOrigin.Activation)], program.SurveilText)
        ], [], []);
    }

    private static Program? Match(CardDefinition definition) =>
        definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
        && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText ? Match(definition.Name, definition.Types, definition.OracleText) : null;

    private static bool IsSurveilShape(ICardAbility ability) => ability is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0 }
        && ability.Id.EndsWith(SurveilSuffix, StringComparison.Ordinal)
        && ability.Effects is [SurveilOneEffect { Origin: SurveilOneOrigin.Activation }];

    internal static bool IsSurveilActivation(ICardAbility ability) =>
        IsSurveilShape(ability) && Programs.Values.Any(program => program.MatchesSurveilCost(ability));

    internal static bool MatchesSource(CardDefinition definition, ICardAbility ability) =>
        Match(definition) is { } program && MatchesSource(definition, ability, program);

    private static bool MatchesSource(CardDefinition definition, ICardAbility ability, Program program) =>
        ability.Id == definition.Id + SurveilSuffix && IsSurveilShape(ability) && program.MatchesSurveilCost(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Match(definition) is { } program
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility mana, ActivatedAbility surveil]
        && mana.Id == definition.Id + ":tap_mana" && mana.Text == program.ManaText && mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Targets.Count == 0 && mana.Activation.Count == 0 && mana.Costs is [TapCost]
        && program.MatchesManaEffect(mana.Effects) && MatchesSource(definition, surveil, program);
}
