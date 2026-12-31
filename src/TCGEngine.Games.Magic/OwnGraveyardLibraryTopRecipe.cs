// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class OwnGraveyardLibraryTopRecipe
{
    private const string Instruction = "Put target card from your graveyard on top of your library.";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Green]);
    private static readonly TargetSpec Target = new("target card in your graveyard", (state, chooser, id) =>
        state.Cards.TryGet(id) is { IsToken: false } card && card.Owner == chooser
        && card.Zone == ZoneId.Of(ZoneKind.Graveyard, chooser));
    private static readonly PutOwnGraveyardCardOnTop Effect = new();

    private sealed record Program(string Type, params (string Set, string Number)[] Printings);

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Reclaim"] = new(MagicCardTypes.Instant, ("Exodus", "120"), ("Magic 2012", "191"),
            ("Magic Origins", "195"), ("Ninth Edition", "264"), ("Seventh Edition", "263")),
        ["Salvage"] = new(MagicCardTypes.Sorcery, ("Portal Second Age", "4")),
        ["False Mourning"] = new(MagicCardTypes.Sorcery, ("Portal Three Kingdoms", "134")),
    };

    internal static bool Knows(string? name) => name is not null && Programs.ContainsKey(name);

    private static bool Matches(string name, string id, string? set, string? number, IReadOnlyList<string> types, string? cost, string text) =>
        Programs.TryGetValue(name, out var program) && cost == "{G}" && text == Instruction && types is [var type] && type == program.Type
        && set is not null && number is not null && program.Printings.Contains((set, number))
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set);

    private static bool Matches(CardDefinition card) => card.OracleText == card.RulesText && card.Keywords.Count == 0
        && card.Abilities.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost, card.OracleText);

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, card.OracleText)
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(Price)], [Target], [Effect], Instruction)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.ManaValue == Price.Value && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, Target)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost price] } spell && IsProgram(spell) && spell.Id == card.Id + ":spell" && spell.Text == Instruction
        && IsPrice(price.Cost) && IsPrice(pool.GetManaCost(card));

    internal static bool IsProgram(ICardAbility ability) => ability.Targets is [var target] && ReferenceEquals(target, Target)
        && ability.Effects is [PutOwnGraveyardCardOnTop];

    internal static bool HasTargetShape(IReadOnlyList<CardInstanceId>? cards, IReadOnlyList<StackItemId>? stack, IReadOnlyList<PlayerId>? players) =>
        cards is [var target] && target.IsValid && stack is { Count: 0 } && players is { Count: 0 };

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == 0 && cost.Colors.SequenceEqual(Price.Colors);

    private sealed class PutOwnGraveyardCardOnTop : EffectComponent
    {
        public override string Id => "magic:own-graveyard-library-top";
        public override string Describe() => Instruction;

        public override void Resolve(EffectContext context)
        {
            if (context.TargetOrNull(0) is { } card && Target.IsLegalTarget(context.State, card.Id, context.Controller))
                context.Runtime.MoveCardToLibraryTop(card.Id, context.Controller);
        }
    }
}
