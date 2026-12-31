// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Mobilize N (CR 702.181a): "Whenever this creature attacks, create N tapped and attacking 1/1 red Warrior creature tokens.
/// Sacrifice them at the beginning of the next end step." The tokens join the combat (never declared as attackers, so no attack
/// triggers) and are sacrificed by the end-step sweep (GraveyardTokenCopyEffect tags). The effect does not say what they
/// attack, so for each token its controller chooses a defending player or a planeswalker one controls (CR 508.4,
/// <see cref="EntryAttackChoice"/>); with one candidate - a duel without planeswalkers - nothing is asked.
/// </summary>
internal static partial class Mobilize
{
    [GeneratedRegex(@"\AMobilize (?<n>\d{1,2})(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static int? CountOf(string line) =>
        Line().Match(line.Trim()) is { Success: true } match
        && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and <= 20 ? n : null;

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (CountOf(line) is not { } count || !card.Types.Contains(MagicCardTypes.Creature)
            || ExactTriggerFallback.Read(card, $"Whenever {card.Name} attacks, draw a card.", index)
                is not TriggeredAbility { Trigger: TriggerType.OnAttacks, Targets.Count: 0 } shape
            || SpellInterpreter.ReadBody("Create a 1/1 red Warrior creature token.") is not { Effects: [CreateTokenEffect warrior] }) return null;
        return new TriggeredAbility(shape.Id, "Mobilize", shape.Trigger, shape.Costs, [], [new MobilizeEffect(count, warrior.TokenDefinitionId)],
            line.Trim(), shape.Conditions, shape.NeedsOnBattlefield, shape.Step);
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Targets.Count: 0, Costs.Count: 0, Effects: [MobilizeEffect mobilize] }
        && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && CountOf(field) == mobilize.Count);
}

internal sealed class MobilizeEffect(int count, string warriorDefinitionId) : ResolutionChoiceEffect, IDeclaresCardDependency
{
    internal int Count { get; } = count;
    internal string WarriorDefinitionId { get; } = warriorDefinitionId;
    public IEnumerable<string> DefinitionIds => [WarriorDefinitionId];

    public override string Id => "mobilize:" + Count.ToString(CultureInfo.InvariantCulture);
    public override string Describe() =>
        $"create {Count} tapped and attacking 1/1 red Warrior creature token{(Count == 1 ? "" : "s")}; sacrifice them at the beginning of the next end step";

    // CR 508.4: the question asked for each token when there is more than one candidate.
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose the player or planeswalker this Warrior token attacks.";
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];
    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        EntryAttackChoice.Options(state, resolution);
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) =>
        EntryAttackChoice.Apply(state, runtime, selected);
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [new EntryAttackChoiceFollowUp(this)];

    public override void Resolve(EffectContext context)
    {
        var combat = context.State.PhaseContext as MagicCombatContext;
        var candidates = combat is not null && combat.AttackingPlayer == context.Controller
            ? EntryAttackChoice.Candidates(context.State, combat, context.Runtime) : [];
        for (var i = 0; i < Count; i++)
        {
            var token = context.Runtime.CreateToken(WarriorDefinitionId, context.Controller, ZoneId.Battlefield);
            context.Runtime.Tap(token.Id);
            token.Tags.Add(GraveyardTokenCopyEffect.SacrificePrefix + (context.State.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup)
                ? context.State.TurnNumber + 1 : context.State.TurnNumber).ToString(CultureInfo.InvariantCulture));
            if (candidates is [var only])
                MagicRules.PutOntoBattlefieldAttacking(context.State, token, only, context.Runtime);
            else if (candidates.Count > 1)
                EntryAttackChoice.Mark(token, context.Resolution, candidates);
        }
        context.Log($"Mobilize: {Count} Warrior token{(Count == 1 ? "" : "s")} enter tapped and attacking.");
        // CR 508.4: one question per token, the first now and the next after each answer (FollowUp).
        if (candidates.Count > 1) base.Resolve(context);
    }
}
