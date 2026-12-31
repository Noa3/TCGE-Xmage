// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class GoblinGatheringRecipe
{
    internal const string Name = "Goblin Gathering";
    private const string Cost = "{2}{R}";
    private const string Text = "Create a number of 1/1 red Goblin creature tokens equal to two plus the number of cards named Goblin Gathering in your graveyard.";
    private static readonly MagicMana.ManaCost Price = new(2, [MagicColors.Red]);
    private static readonly TokenDefinitionSpec Goblin = TokenDefinitionReader.Read("Create a 1/1 red Goblin creature token.")
        ?? throw new InvalidOperationException("The printed Goblin token could not be read.");
    private static readonly GatherGoblinsEffect Effect = new();

    private static bool Matches(string name, string id, string? set, string? number, string? cost, IReadOnlyList<string> types, string text) =>
        name == Name && (set, number) is ("Ravnica Allegiance", "104") or ("Arena Beginner Set", "71")
        && id == XmageCard.Slug(Name) + "|" + XmageCard.Slug(set!)
        && cost == Cost && types is [MagicCardTypes.Sorcery] && text == Text;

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

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Matches(card) ? Goblin : null;

    internal static bool IsProgram(ICardAbility ability) => ability.Effects is [GatherGoblinsEffect];

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.ManaValue == 2 && pool.GetManaCost(card) is { Value: 2, Colors: [MagicColors.Red] }
        && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
          Costs: [MagicManaCost { Cost: { Value: 2, Colors: [MagicColors.Red] } }] } spell
        && IsProgram(spell) && spell.Id == card.Id + ":spell" && spell.Text == Text
        && pool.RuntimeTokenDefinitionOf(Goblin.DefinitionId) is not null;

    private sealed class GatherGoblinsEffect : EffectComponent, IDeclaresCardDependency
    {
        public override string Id => "token_group:goblin-gathering";
        public IEnumerable<string> DefinitionIds { get { yield return Goblin.DefinitionId; } }
        public override string Describe() => Text;

        public override void Resolve(EffectContext ctx)
        {
            var graveyard = ZoneId.Of(ZoneKind.Graveyard, ctx.Controller);
            var copies = ctx.State.Cards.InZone(graveyard).Count(card =>
                !card.IsToken && ctx.State.Cards.GetDefinition(card.Id).Name == Name);
            // The physical spell is still on the stack here. Other printings share its card name.
            foreach (var token in ctx.Runtime.CreateBattlefieldTokensTogether(Goblin.DefinitionId, ctx.Controller, 2 + copies))
                ctx.Log($"Create a {ctx.State.Cards.GetDefinition(token.Id).Name} token.");
        }
    }
}
