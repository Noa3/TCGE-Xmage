// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Nettling Imp / Norritt: "{T}: Choose target non-Wall creature the active player has controlled
/// continuously since the beginning of the turn. That creature attacks this turn if able. If it
/// doesn't, destroy it at the beginning of the next end step." (Nettling Imp adds "only during an
/// opponent's turn"; Norritt also has "{T}: Untap target blue creature."). The chosen creature is
/// stamped; at the beginning of the next end step the stamp is swept and creatures that never
/// attacked this turn (no AttackedThisTurnCondition stamp) are destroyed. Continuous control
/// since the turn began is read from TurnEnteredPlay (entered before this turn) under the active
/// player's control — a mid-turn steal is not tracked separately.</summary>
internal static class NettlingImpRecipe
{
    internal const string ImpName = "Nettling Imp";
    internal const string NorrittName = "Norritt";
    private const string AbilitySuffix = ":nettling_imp_choose";

    private const string ChooseBody =
        "Choose target non-Wall creature the active player has controlled continuously since the beginning of the turn. That creature attacks this turn if able. If it doesn't, destroy it at the beginning of the next end step.";

    private static readonly ICondition BeforeAttackersDeclared = new PredicateCondition("before attackers are declared", context =>
        context.State.Phase == nameof(MagicPhase.PrecombatMain)
        || context.State.PhaseContext is MagicCombatContext combat && combat.Current == CombatStep.DeclareAttackers);

    private static readonly ICondition DuringOpponentsTurn = new PredicateCondition("during an opponent's turn", context =>
        context.State.ActivePlayer != context.Controller);

    internal static readonly TargetSpec NonWallActivePlayerCreature = new(
        "target non-Wall creature the active player has controlled continuously since the beginning of the turn",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
            && !MagicRules.HasCurrentSubtype(state, id, "Wall")
            && card.Controller == state.ActivePlayer
            && card.TurnEnteredPlay < state.TurnNumber);

    internal static readonly TargetSpec BlueCreature = new("target blue creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && MagicRules.HasCurrentColor(state, id, "blue"));

    private static bool MatchesImp(string text) =>
        text.Split('$', StringSplitOptions.TrimEntries) is [var field]
        && (field == "{T}: " + ChooseBody + " Activate this ability only during an opponent's turn, before attackers are declared."
            || field == "{tap}: " + ChooseBody + " Activate this ability only during an opponent's turn, before attackers are declared.");

    private static bool MatchesNorritt(string text)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        return fields.Length == 2
            && (fields[0] is "{tap}: Untap target blue creature." or "{T}: Untap target blue creature.")
            && (fields[1] == "{tap}: " + ChooseBody + " Activate this ability only before attackers are declared."
                || fields[1] == "{T}: " + ChooseBody + " Activate this ability only before attackers are declared.");
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name == ImpName && MatchesImp(card.OracleText))
        {
            var field = card.OracleText.Split('$', StringSplitOptions.TrimEntries)[0];
            return new([
                new ActivatedAbility(card.Id + AbilitySuffix, "Choose target non-Wall creature", [new TapCost()],
                    [NonWallActivePlayerCreature], [new NorrittMustAttackEffect()], field,
                    activation: [BeforeAttackersDeclared, DuringOpponentsTurn]),
            ], [], []);
        }
        if (card.Name == NorrittName && MatchesNorritt(card.OracleText))
        {
            var fields = card.OracleText.Split('$', StringSplitOptions.TrimEntries);
            return new([
                new ActivatedAbility(card.Id + ":untap", "Untap target blue creature", [new TapCost()],
                    [BlueCreature], [new UntapTargetEffect()], fields[0]),
                new ActivatedAbility(card.Id + AbilitySuffix, "Choose target non-Wall creature", [new TapCost()],
                    [NonWallActivePlayerCreature], [new NorrittMustAttackEffect()], fields[1],
                    activation: [BeforeAttackersDeclared]),
            ], [], []);
        }
        return new([], [card.OracleText], []);
    }

    private static bool IsChooseAbility(CardDefinition card, ICardAbility ability, bool opponentsTurn)
    {
        if (ability is not ActivatedAbility activated
            || activated.Id != card.Id + AbilitySuffix || activated.Costs is not [TapCost]
            || activated.Targets is not [var target] || !ReferenceEquals(target, NonWallActivePlayerCreature)
            || activated.Effects is not [NorrittMustAttackEffect])
            return false;
        return opponentsTurn
            ? activated.Activation is [var before, var during] && ReferenceEquals(before, BeforeAttackersDeclared) && ReferenceEquals(during, DuringOpponentsTurn)
            : activated.Activation is [var only] && ReferenceEquals(only, BeforeAttackersDeclared);
    }

    internal static bool Supports(CardDefinition card, ICardAbility ability) =>
        (card.Name == ImpName && MatchesImp(card.OracleText) && IsChooseAbility(card, ability, opponentsTurn: true))
        || (card.Name == NorrittName && MatchesNorritt(card.OracleText) && IsChooseAbility(card, ability, opponentsTurn: false));

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (MagicCardPool.StaticEffectsOf(card).Count != 0 || card.OracleText != card.RulesText) return false;
        if (card.Name == ImpName)
            return MatchesImp(card.OracleText)
                && pool.GetAbilities(card) is [var ability] && Supports(card, ability);
        if (card.Name == NorrittName)
            return MatchesNorritt(card.OracleText)
                && pool.GetAbilities(card) is [ActivatedAbility untap, var choose]
                && untap.Costs is [TapCost] && ReferenceEquals(untap.Targets.SingleOrDefault(), BlueCreature)
                && untap.Effects is [UntapTargetEffect] && Supports(card, choose);
        return false;
    }
}

/// <summary>"That creature attacks this turn if able. If it doesn't, destroy it at the beginning
/// of the next end step." (Nettling Imp / Norritt).</summary>
internal sealed class NorrittMustAttackEffect : EffectComponent
{
    internal const string Kind = "magic.norritt-must-attack";

    public override string Id => "norritt-must-attack";
    public override string Describe() => "that creature attacks this turn if able; if it doesn't, destroy it at the beginning of the next end step";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.TurnBound.RemoveAll(effect => effect.Kind == Kind);
        target.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
        context.Log($"{MagicCardNames.Name(context, target)} must attack this turn if able.");
    }

    /// <summary>At the beginning of the end step: stamped creatures that never attacked this turn
    /// are destroyed (collected in CollectStepTriggers beside the other end-step sweeps).</summary>
    internal static void DestroyDue(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Cards.All().Where(card => card.TurnBound.Any(effect => effect.Kind == Kind)
                     && card.Zone.Kind != ZoneKind.Battlefield))
            card.TurnBound.RemoveAll(effect => effect.Kind == Kind);
        foreach (var card in state.Battlefields.Where(card => card.TurnBound.Any(effect => effect.Kind == Kind)).ToArray())
        {
            card.TurnBound.RemoveAll(effect => effect.Kind == Kind);
            if (card.HasTurnBound(AttackedThisTurnCondition.Kind)) continue;
            runtime.DestroyPermanent(card.Id, "Nettling Imp", allowRegeneration: true);
            runtime.Log($"{MagicCardNames.Name(state, card)} didn't attack this turn and is destroyed.");
        }
    }
}
