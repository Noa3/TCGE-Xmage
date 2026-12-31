// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Wretched: "At end of combat, gain control of all creatures blocking The Wretched for as
/// long as you control The Wretched." The trigger collects at the end of combat step like the
/// clockworks'; the stolen blockers carry a link stamp naming the Wretched (source id and the
/// gaining controller), and the state-based sweep returns them to their owner's control once
/// that link breaks.</summary>
internal static partial class TheWretchedRecipe
{
    internal const string Name = "The Wretched";

    [GeneratedRegex(@"\AAt end of combat, gain control of all creatures blocking (?<who>.+?) for as long as you control (?<who2>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    private static bool Names(string who, string cardName) =>
        who == cardName || who == "this creature" || who == "this permanent"
        || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')];

    private static bool Matches(string name, string text) =>
        Line().Match(text.Trim()) is { Success: true } match
        && Names(match.Groups["who"].Value, name) && Names(match.Groups["who2"].Value, name);

    internal static TriggeredAbility? Read(XmageCard card, string text, string id) =>
        Matches(card.Name, text)
            ? new TriggeredAbility(id, "At end of combat", TriggerType.OnEndOfCombat, [], [],
                [new GainControlOfBlockersEffect()], text.Trim(), needsOnBattlefield: true, step: "")
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEndOfCombat, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Step.Length: 0, Conditions.Count: 0, Effects: [GainControlOfBlockersEffect] }
        && Matches(definition.Name, ability.Text);

    internal static bool IsTrigger(CardDefinition definition, TriggeredAbility ability) => Supports(definition, ability);
}

/// <summary>Gain control of every creature blocking the source; stamps each with the link to the
/// source (id and gaining controller) that <see cref="Release"/> reads.</summary>
internal sealed class GainControlOfBlockersEffect : EffectComponent
{
    internal const string LinkPrefix = "magic.wretched-link:";

    public override string Id => "gain-control-of-blockers";
    public override string Describe() => "gain control of all creatures blocking this creature for as long as you control it";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var stolen = 0;
        foreach (var blockerId in source.BlockedBy.ToArray())
        {
            if (context.State.Cards.TryGet(blockerId) is not { Zone.Kind: ZoneKind.Battlefield } blocker) continue;
            blocker.Controller = context.Controller;
            blocker.TurnBound.RemoveAll(effect => effect.Kind.StartsWith(LinkPrefix, StringComparison.Ordinal));
            blocker.TurnBound.Add(new TurnBoundEffect(LinkPrefix,
                FormattableString.Invariant($"{source.Id.Value}:{context.Controller.Value}"), null));
            stolen++;
        }
        context.Log(stolen == 0
            ? "No creature blocked it; nothing is gained."
            : FormattableString.Invariant($"{context.Controller} gains control of {stolen} blocking creature(s)."));
    }

    /// <summary>State-based release: a stolen creature whose Wretched link broke (the Wretched
    /// left the battlefield or changed controller) returns to its owner's control.</summary>
    internal static void Release(MatchState state)
    {
        foreach (var card in state.Cards.All().ToArray())
        {
            string? keyword = null;
            foreach (var effect in card.TurnBound)
                if (effect.Kind.StartsWith(LinkPrefix, StringComparison.Ordinal)) keyword = effect.Keyword;
            if (keyword is null) continue;
            var parts = keyword.Split(':');
            var holds = parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var sourceValue)
                && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var controllerValue)
                && state.Cards.TryGet(new CardInstanceId(sourceValue)) is { Zone.Kind: ZoneKind.Battlefield } source
                && source.Controller.Value == controllerValue;
            // Only the broken link is retired: the sweep can run earlier in the same
            // state-based round that then kills the Wretched.
            if (holds) continue;
            card.TurnBound.RemoveAll(effect => effect.Kind.StartsWith(LinkPrefix, StringComparison.Ordinal));
            if (card.Zone.Kind == ZoneKind.Battlefield && card.Controller != card.Owner)
                card.Controller = card.Owner;
        }
    }
}

public sealed partial class MagicRules
{
    /// <summary>CR 511.2: The Wretched's end-of-combat ability triggers as the end of combat step
    /// begins, for a Wretched that fought this combat.</summary>
    private void CollectWretchedEndOfCombatTriggers(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        var combatants = combat.Attackers.Concat(combat.BlockingCreatures ?? []).Distinct().ToArray();
        if (combatants.Length == 0) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnEndOfCombat,
                     "the end of combat step", combatants,
                     (definition, ability) => TheWretchedRecipe.Supports(definition, ability)))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }
}
