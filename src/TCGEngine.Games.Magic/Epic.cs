// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Epic (CR 702.50): "For the rest of the game, you can't cast spells. At the beginning of each of your upkeeps, copy this spell except
/// for its epic ability." As the epic spell resolves, its controller is marked (player resources, snapshotted): casting spells is
/// refused from then on, and each of that player's upkeeps binds the epic trigger, whose resolution puts a copy of the spell's
/// program on the stack. Only epic spells without targets are admitted (a copy keeps the original's targets, which are not
/// recorded here).
/// </summary>
internal static partial class Epic
{
    internal const string CantCast = "magic.epic.cant-cast";
    internal const string SpellPrefix = "magic.epic:";

    [GeneratedRegex(@"\AEpic(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.OracleText.Contains("Epic", StringComparison.Ordinal) && definition.OracleText.Split('$').Any(IsLine);

    internal static TriggeredAbility Ability(string cardId, string text) =>
        new($"{cardId}:epic", "Epic", TriggerType.OnTurnStart, [], [], [new EpicCopyEffect()], text, [new SelfCastOnlyCondition()],
            needsOnBattlefield: false, step: "");

    internal static bool IsEpic(TriggeredAbility ability) =>
        ability is { Effects: [EpicCopyEffect], Conditions: [SelfCastOnlyCondition], Targets.Count: 0 };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsEpic(ability) && definition.OracleText.Split('$').Any(field => IsLine(field) && field.Trim() == ability.Text);

    internal static bool CannotCast(MatchState state, PlayerId player) => state.Player(player).Resources[CantCast] > 0;
}

internal sealed class EpicCopyEffect : EffectComponent
{
    public override string Id => "epic-copy";
    public override string Describe() => "copy this spell except for its epic ability";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Epic copies are put on the stack by the Magic rules module.");
}

public sealed partial class MagicRules
{
    // CR 702.50a: the resolved epic spell's controller can't cast spells, and each of their upkeeps copies it.
    private static void MarkEpic(MatchState state, PlayerId controller, CardInstanceId card)
    {
        var resources = state.Player(controller).Resources;
        resources.Set(Epic.CantCast, 1);
        resources.Set(Epic.SpellPrefix + card.Value.ToString(CultureInfo.InvariantCulture), 1);
    }

    private void BindEpicCopies(MatchState state, IEffectRuntime runtime)
    {
        // CR 805.4a: with shared team turns each active player's upkeep begins.
        foreach (var player in state.ActivePlayers)
        foreach (var key in state.Player(player).Resources.Amounts.Where(pair => pair.Value > 0
                     && pair.Key.StartsWith(Epic.SpellPrefix, StringComparison.OrdinalIgnoreCase)).Select(pair => pair.Key).OrderBy(key => key, StringComparer.Ordinal).ToArray())
        {
            if (!long.TryParse(key[Epic.SpellPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || state.Cards.TryGet(new CardInstanceId(id)) is not { } card) continue;
            foreach (var ability in _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card.Id)).Where(Epic.IsEpic))
            {
                _waitingTriggers.Add(new TriggerEngine.Pending
                {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{card.Id}:{_triggers.NextSequence++}"),
                    Ability = ability, Source = card.Id, Controller = player, Reason = "epic",
                });
                runtime.Log($"{player} has a waiting trigger: Epic");
            }
        }
    }

    // A copy of the epic spell's own program (without epic), its card the copied card; it is not cast.
    private void CopyEpicSpell(EffectContext context)
    {
        var state = context.State;
        if (state.Cards.TryGet(context.Resolution.Source) is not { } card) return;
        var definition = state.Cards.GetDefinition(card.Id);
        var program = _pool.AsSpellAbility(definition);
        var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), program, card.Id, context.Controller, []);
        var copy = new StackEntry(new StackItemId(_nextStackId++), CardInstanceId.None, resolution.Id, "Copy of " + definition.Name,
            context.Controller, resolution);
        state.PushStack(copy);
        context.Runtime.Emit(new StackItemPushedEvent(copy.Id, copy.Description));
        CollectCopyTriggers(state, copy, context.Runtime);
        context.Log($"Epic copies {definition.Name}.");
    }
}
