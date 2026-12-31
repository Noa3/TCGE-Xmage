// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class FlurryOfWingsRecipe
{
    internal const string Name = "Flurry of Wings";
    private const string Cost = "{G}{W}{U}";
    private const string Text = "Put X 1/1 white Bird Soldier creature tokens with flying onto the battlefield, where X is the number of attacking creatures.";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Green, MagicColors.White, MagicColors.Blue]);
    private static readonly TokenDefinitionSpec BirdSoldier = TokenDefinitionReader.Read("Create a 1/1 white Bird Soldier creature token with flying.")
        ?? throw new InvalidOperationException("The printed Bird Soldier token could not be read.");
    private static readonly CreateAttackerTokensEffect Effect = new();

    private static bool Matches(string name, string id, string? set, string? number, string? cost, IReadOnlyList<string> types, string text) =>
        name == Name && id == "flurry-of-wings|alara-reborn" && set == "Alara Reborn" && number == "127"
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

    internal static bool IsProgram(ICardAbility ability) => ability.Effects is [var effect] && ReferenceEquals(effect, Effect);

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Matches(card) ? BirdSoldier : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.ManaValue == 0 && pool.GetManaCost(card) is { Value: 0, Colors: [MagicColors.Green, MagicColors.White, MagicColors.Blue] }
        && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
          Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Green, MagicColors.White, MagicColors.Blue] } }],
          Effects: [var effect] } spell
        && ReferenceEquals(effect, Effect) && spell.Id == card.Id + ":spell" && spell.Text == Text
        && pool.RuntimeTokenDefinitionOf(BirdSoldier.DefinitionId) is not null;

    internal static MagicMana.ManaCost InPrintedPaymentOrder(CardDefinition card, MagicMana.ManaCost lockedCost)
    {
        // Saved payments retain the locked symbol counts, not their order. Reorder only the
        // intended symbol mix, retaining the locked generic amount (which modifiers can change).
        if (card.Name == Name && Matches(card) && !lockedCost.Colors.SequenceEqual(Price.Colors)
            && lockedCost.Colors.Order().SequenceEqual(Price.Colors.Order()))
            return new MagicMana.ManaCost(lockedCost.Value, Price.Colors);
        return lockedCost;
    }

    private sealed class CreateAttackerTokensEffect : EffectComponent, IDeclaresCardDependency
    {
        public IEnumerable<string> DefinitionIds { get { yield return BirdSoldier.DefinitionId; } }
        public override string Id => $"token_group:{BirdSoldier.DefinitionId}:per-attacking-creature";
        public override string Describe() => "create one white Bird Soldier token with flying per attacking creature";

        public override void Resolve(EffectContext ctx)
        {
            var count = ctx.State.Battlefields.Count(card => card.IsAttacking
                && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature));
            foreach (var token in ctx.Runtime.CreateBattlefieldTokensTogether(BirdSoldier.DefinitionId, ctx.Controller, count))
                ctx.Log($"Create a {ctx.State.Cards.GetDefinition(token.Id).Name} token.");
        }
    }
}
