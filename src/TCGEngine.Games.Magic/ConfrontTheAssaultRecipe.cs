// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ConfrontTheAssaultRecipe
{
    internal const string Name = "Confront the Assault";
    private const string Cost = "{4}{W}";
    private const string Tokens = "Create three 1/1 white Spirit creature tokens with flying.";
    private const string Text = "Cast this spell only if a creature is attacking you.$" + Tokens;
    private static readonly MagicMana.ManaCost Price = new(4, [MagicColors.White]);
    private static readonly TokenDefinitionSpec Spirit = TokenDefinitionReader.Read(Tokens)
        ?? throw new InvalidOperationException("The printed Spirit token could not be read.");
    private static readonly BattlefieldTokenGroupEffect Effect = new(Spirit.DefinitionId, 3);

    private static bool Matches(string name, string id, string? set, string? number, string? cost, IReadOnlyList<string> types, string text) =>
        name == Name && set == "Arena Beginner Set" && number == "6"
        && id == "confront-the-assault|arena-beginner-set"
        && cost == Cost && types is [MagicCardTypes.Instant] && text == Text;

    private static bool Matches(CardDefinition card) =>
        Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == Text && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.Abilities.Count == 0 && card.Keywords.Count == 0;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [], [Effect], Text)
        : null;

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Matches(card) ? Spirit : null;

    internal static bool IsProgram(ICardAbility ability) =>
        ability.Effects is [var effect] && ReferenceEquals(effect, Effect);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.ManaValue == 4 && pool.GetManaCost(card) is { Value: 4, Colors: [MagicColors.White] }
        && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
          Costs: [MagicManaCost { Cost: { Value: 4, Colors: [MagicColors.White] } }] } spell
        && IsProgram(spell) && spell.Id == card.Id + ":spell" && spell.Text == Text
        && pool.RuntimeTokenDefinitionOf(Spirit.DefinitionId) is not null;
}
