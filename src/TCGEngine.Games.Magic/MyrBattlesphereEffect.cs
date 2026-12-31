// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever Myr Battlesphere attacks, you may tap X untapped Myr you control. If
/// you do, Myr Battlesphere gets +X/+0 until end of turn and deals X damage to
/// defending player." (Myr Battlesphere; newer printings add "or planeswalker
/// it's attacking"): the tapped Myr are chosen on resolution, X is their count,
/// and the pump and damage run as the follow-up with the full resolution.
/// </summary>
internal static partial class MyrBattlesphereTriggers
{
    [GeneratedRegex(@"\AWhenever (?<who>.+?) attacks, you may (?:tap|tapped) X untapped Myr you control\. If you do, \k<who> gets \+X/\+0 until end of turn and deals X damage to (?<tail>defending player|the player or planeswalker it's attacking)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        if (Line().Match(text.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != card.Name && !(card.Name.Contains(',') && who == card.Name[..card.Name.IndexOf(',')])) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", card.Name, TriggerType.OnAttacks, [], [],
            [new MyrBattlesphereChoiceEffect(match.Groups["tail"].Value.StartsWith("the player", StringComparison.Ordinal))],
            text.Trim(), [new BattleCryRecipe.SelfDeclaredAttackCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition],
            Effects: [MyrBattlesphereChoiceEffect choice] }
        && Line().Match(ability.Text) is { Success: true } match
        && (match.Groups["who"].Value == definition.Name
            || definition.Name.Contains(',') && match.Groups["who"].Value == definition.Name[..definition.Name.IndexOf(',')])
        && choice.OrPlaneswalker == match.Groups["tail"].Value.StartsWith("the player", StringComparison.Ordinal);
}

internal sealed class MyrBattlesphereChoiceEffect(bool orPlaneswalker) : ResolutionChoiceEffect
{
    internal bool OrPlaneswalker { get; } = orPlaneswalker;

    public override string Id => $"myr-battlesphere-tap:{(OrPlaneswalker ? "walker" : "player")}";
    public override string Describe() =>
        $"you may tap X untapped Myr you control; if you do, Myr Battlesphere gets +X/+0 until end of turn and deals X damage to {(OrPlaneswalker ? "the player or planeswalker it's attacking" : "defending player")}";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose untapped Myr to tap.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Battlefields
            .Where(card => card.Controller == controller && !card.IsTapped
                && MagicRules.HasCurrentSubtype(state, card.Id, "Myr"))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => options;

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        [new MyrBattlespherePumpEffect(selected.ToArray(), OrPlaneswalker)];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

/// <summary>Taps the chosen Myr, pumps the Battlesphere, and deals the damage (its follow-up).</summary>
internal sealed class MyrBattlespherePumpEffect(string[] selected, bool orPlaneswalker) : EffectComponent
{
    internal string[] Selected { get; } = selected;
    internal bool OrPlaneswalker { get; } = orPlaneswalker;

    public override string Id => $"myr-battlesphere-pump:{string.Join(",", Selected)}:{(OrPlaneswalker ? "walker" : "player")}";
    public override string Describe() => "tap those Myr; Myr Battlesphere gets +X/+0 until end of turn and deals X damage";

    public override void Resolve(EffectContext context)
    {
        var state = context.State;
        var tapped = 0;
        foreach (var id in Selected)
        {
            if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) continue;
            var myr = new CardInstanceId(value);
            if (state.Cards.TryGet(myr) is not { Zone.Kind: ZoneKind.Battlefield } card
                || card.Controller != context.Controller || card.IsTapped
                || !MagicRules.HasCurrentSubtype(state, myr, "Myr")) continue;
            context.Runtime.Tap(myr);
            tapped++;
        }
        if (tapped == 0) return;
        var source = context.State.Cards.TryGet(context.Resolution.Source);
        if (source is not null)
            context.Runtime.AddCounterModifier(source.Id,
                new StatModifier("power", tapped, source.Id.Value.ToString(CultureInfo.InvariantCulture), state.TurnNumber));
        if (state.PhaseContext is not MagicCombatContext combat) return;
        var attacker = context.Resolution.Source;
        if (OrPlaneswalker && MagicRules.AttackedPlaneswalker(state, combat, attacker) is { } walker)
        {
            MagicRules.DealSourceDamageToPermanent(state, context.Runtime, attacker, walker, tapped, Describe());
            return;
        }
        var defender = combat.DefenderOf(attacker);
        if (defender.IsValid && state.TryGetPlayer(defender, out var seat) && !seat.HasLost)
            context.Runtime.DealDamageToPlayer(new PlayerDamage(attacker, context.Controller, defender, tapped));
    }
}
