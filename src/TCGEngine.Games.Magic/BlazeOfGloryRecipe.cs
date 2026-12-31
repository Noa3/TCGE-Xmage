// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BlazeOfGloryRecipe
{
    internal const string Name = "Blaze of Glory";
    private const string SpellSuffix = ":spell";
    private const string Cost = "{W}";
    private const string CastText = "Cast Blaze of Glory only during combat before blockers are declared.";
    private const string BlockText = "Target creature defending player controls can block any number of creatures this turn. It blocks each attacking creature this turn if able.";
    private const string Text = CastText + "$" + BlockText;
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.White]);

    private sealed record PrintingInfo(string Id, string Edition, string Slot, string Rarity);
    // The bundled XMage slots for the physical Alpha, Beta, Unlimited and Masters Edition IV
    // printings differ from their collector numbers.
    private static readonly PrintingInfo[] Printings =
    [
        new("blaze-of-glory|limited-edition-alpha", "Limited Edition Alpha", "190", "R"),
        new("blaze-of-glory|limited-edition-beta", "Limited Edition Beta", "191", "R"),
        new("blaze-of-glory|unlimited-edition", "Unlimited Edition", "190", "R"),
        new("blaze-of-glory|masters-edition-iv", "Masters Edition IV", "7", "U"),
    ];
    private static readonly IReadOnlyDictionary<string, PrintingInfo> ByEdition =
        Printings.ToDictionary(printing => printing.Edition, StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, PrintingInfo> ById =
        Printings.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    private static readonly TargetSpec Target = new("target creature the defending player controls", (state, id) =>
        state.PhaseContext is MagicCombatContext { DefendingPlayer: var defender }
        && state.TryGetPlayer(defender, out var player) && !player.HasLost
        && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } creature && creature.Controller == defender
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));

    internal static bool IsCandidate(CardDefinition card) => card.Name == Name
        && card.SetCode is not null && ByEdition.ContainsKey(card.SetCode);

    internal static string? SpellSource(ICardAbility? ability) => ability?.Id is { } id
        && id.EndsWith(SpellSuffix, StringComparison.Ordinal) && ById.ContainsKey(id[..^SpellSuffix.Length])
        ? id[..^SpellSuffix.Length] : null;

    private static bool Matches(string id, string name, string? edition, string? slot, string? rarity, string? cost, string text) =>
        name == Name && edition is not null && ByEdition.TryGetValue(edition, out var printing)
        && (id, slot, rarity, cost, text) == (printing.Id, printing.Slot, printing.Rarity, Cost, Text);

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card) =>
        Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.OracleText)
        && card.Types is [MagicCardTypes.Instant] && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([], [], []) : null;

    private static bool Matches(CardDefinition card) =>
        Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.OracleText)
        && card.RulesText == Text && card.Types is [MagicCardTypes.Instant] && card.ManaValue == 0 && card.ManaColors is ["White"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0 && card.Abilities.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? price) =>
        Matches(card) && (price is not { } actual || actual.Value == 0 && actual.Colors.SequenceEqual(Price.Colors))
            ? new(card.Id + SpellSuffix, Name, [new MagicManaCost(Price)], [Target], [new RequireBlocksInstruction()], Text) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            Id: var spellId, Text: Text, IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Effects: [RequireBlocksInstruction], Targets: [var spellTarget],
        } spell && spellId == card.Id + SpellSuffix && ReferenceEquals(spellTarget, Target)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card) is [var castTarget] && ReferenceEquals(castTarget, Target)
        && ImportedTextCoverage.AcceptBlazeOfGloryPrice(pool, card, spell);

    internal static bool CastWindow(string phase, object? context) => phase == nameof(MagicPhase.Combat)
        && context is MagicCombatContext { Current: CombatStep.BeginningOfCombatPriority or CombatStep.BeforeBlockersPriority };

    private sealed class RequireBlocksInstruction : EffectComponent
    {
        public override string Id => "blaze-of-glory:block-each-attacker";
        public override string Describe() => BlockText;

        public override void Resolve(EffectContext context)
        {
            if (context.TargetOrNull(0) is not { } target) return;
            // Each resolved spell contributes a requirement, even when the permission overlaps.
            target.TurnBound.Add(new(MagicRules.BlockEachAttackerThisTurn, null, context.State.TurnNumber));
            context.Log("The target creature can block any number of creatures and blocks each attacker this turn if able.");
        }
    }
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptBlazeOfGloryPrice(MagicCardPool pool, CardDefinition card, ActivatedAbility spell) =>
        PriceMatches(pool, card, spell, 0, [MagicColors.White]);
}
