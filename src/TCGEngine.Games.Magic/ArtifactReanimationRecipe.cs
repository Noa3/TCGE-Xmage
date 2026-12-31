// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ArtifactReanimationRecipe
{
    private const string Instruction = "Return target artifact card from your graveyard to the battlefield.";
    private static readonly TargetSpec Target = new("target artifact card in your graveyard", (state, chooser, id) =>
        state.Cards.TryGet(id) is { IsToken: false } card && card.Owner == chooser
        && card.Zone == ZoneId.Of(ZoneKind.Graveyard, chooser) && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Artifact));
    private static readonly ArtifactReanimationEffect Effect = new();

    private sealed record Program(string PrintedCost, MagicMana.ManaCost Cost, params (string Set, string Number)[] Printings);
    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Argivian Restoration"] = new("{2}{U}{U}", new(2, [MagicColors.Blue, MagicColors.Blue]),
            ("Duel Decks: Elspeth vs. Tezzeret", "69"), ("Weatherlight", "34"), ("Double Masters", "42")),
        ["Refurbish"] = new("{3}{W}", new(3, [MagicColors.White]), ("Kaladesh", "25")),
    };

    internal static bool Knows(string? name) => name is not null && Programs.ContainsKey(name);

    private static Program? Match(string name, string id, string? set, string? number, IReadOnlyList<string> types, string? cost, string text) =>
        Programs.TryGetValue(name, out var program) && text == Instruction && cost == program.PrintedCost && types is [MagicCardTypes.Sorcery]
        && set is not null && number is not null && program.Printings.Contains((set, number))
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) ? program : null;

    private static Program? Match(CardDefinition card) => card.OracleText == card.RulesText && card.Keywords.Count == 0
        && card.Abilities.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
            ? Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost, card.OracleText) : null;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, card.OracleText) is not null
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Cost)], [Target], [Effect], Instruction)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && card.ManaValue == program.Cost.Value && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, Target)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost price] } spell && IsProgram(spell) && spell.Id == card.Id + ":spell" && spell.Text == Instruction
        && SameCost(price.Cost, program.Cost) && SameCost(pool.GetManaCost(card), program.Cost);

    internal static bool IsProgram(ICardAbility ability) => ability.Targets is [var target] && ReferenceEquals(target, Target)
        && ability.Effects is [ArtifactReanimationEffect];

    private static bool SameCost(MagicMana.ManaCost first, MagicMana.ManaCost second) =>
        first.Value == second.Value && first.Colors.SequenceEqual(second.Colors);

    private sealed class ArtifactReanimationEffect : EffectComponent
    {
        public override string Id => "returnGraveyardArtifactToBattlefield";
        public override string Describe() => "return target artifact card from your graveyard to the battlefield";

        public override void Resolve(EffectContext context)
        {
            if (context.TargetOrNull(0) is not { } card || !Target.IsLegalTarget(context.State, card.Id, context.Controller)) return;
            context.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
            context.Log($"Return {MagicCardNames.Name(context, card)} to the battlefield.");
        }
    }
}
