// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BrackishBlunderRecipe
{
    internal const string Name = "Brackish Blunder";
    private const string Set = "The Lost Caverns of Ixalan";
    private const string Printing = "brackish-blunder|the-lost-caverns-of-ixalan";
    private const string Cost = "{1}{U}";
    private const string Text = "Return target creature to its owner's hand. If it was tapped, create a Map token.";
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.Blue]);
    private static readonly TargetSpec Creature = new("target creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
    private static readonly BounceWithMapEffect Effect = new();

    private static bool Matches(string id, string set, string number, string cost, string text, IReadOnlyList<string> types) =>
        id == Printing && set == Set && number == "46" && cost == Cost && text == Text && types is [MagicCardTypes.Instant];

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => new([], Matches(card.Id, card.SetName,
        card.CollectorNumber, card.ManaCost, card.OracleText, card.Types) && card.Power.Length == 0 && card.Toughness.Length == 0
        ? [] : [card.OracleText], []);

    internal static bool CreatesMap(CardDefinition def) => def.Name == Name && def.OracleText == def.RulesText
        && Matches(def.Id, def.SetCode, def.CollectorNumber, def.PrintedManaCost ?? string.Empty, def.OracleText, def.Types)
        && def.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && def.Keywords.Count == 0
        && def.ManaValue == Price.Value && def.ManaColors is ["Blue" or "U"];

    internal static ICardAbility? ReadSpell(CardDefinition def) => CreatesMap(def)
        ? new ActivatedAbility(Printing + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [Creature], [Effect], Text) : null;

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
        { IsManaAbility: false, Activation.Count: 0, Costs: [MagicManaCost mana], Targets: [var target], Effects: [var effect] }
        && ability.Id == Printing + ":spell" && ability.Text == Text && SamePrice(mana.Cost)
        && ReferenceEquals(target, Creature) && ReferenceEquals(effect, Effect);

    internal static bool Accept(MagicCardPool pool, CardDefinition def) => CreatesMap(def)
        && IsProgram(pool.SpellEntryOf(def.Id)) && SamePrice(pool.GetManaCost(def))
        && pool.GetTargetSpecs(def) is [var target] && ReferenceEquals(target, Creature)
        && pool.GetAbilities(def).Count == 0 && MagicCardPool.StaticEffectsOf(def).Count == 0;

    private static bool SamePrice(MagicMana.ManaCost cost) => cost.Value == Price.Value && cost.Colors.SequenceEqual(Price.Colors);
}

internal sealed class BounceWithMapEffect : EffectComponent, IDeclaresCardDependency
{
    private static readonly ReturnToHandEffect Bounce = new();
    internal static readonly CreateTokenEffect CreateMap = new(MapTokenRecipe.Token.DefinitionId, 1);
    public IEnumerable<string> DefinitionIds => CreateMap.DefinitionIds;
    public override string Id => "bounce-with-map-if-tapped";
    public override string Describe() => "return target creature to its owner's hand; if it was tapped, create a Map token";

    internal static void ReturnToHand(EffectContext ctx) => Bounce.Resolve(ctx);

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        // CR 608.2h: use the object immediately before it leaves the battlefield.
        var wasTapped = target.IsTapped;
        ReturnToHand(ctx);
        if (wasTapped) CreateMap.Resolve(ctx);
    }
}
