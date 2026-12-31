// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a creature dealt damage by ~ this turn dies, &lt;exact body&gt;." (Sengir Vampire). A source with this sentence
/// marks each creature it deals damage to (a TurnBound entry "source@turn", snapshotted with the creature); when such a
/// creature dies the same turn, MagicRules collects the trigger of every marking source that is still on the battlefield.
/// </summary>
internal static class DamagedDeathTriggers
{
    internal const string Marker = "magic.damaged-by";
    private static readonly string[] Subjects = ["this creature"];

    private static IEnumerable<string> Heads(string name) =>
        Subjects.Prepend(name).Select(subject => $"Whenever a creature dealt damage by {subject} this turn dies, ");

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body) =>
        Heads(card.Name).FirstOrDefault(head => text.StartsWith(head, StringComparison.Ordinal)) is { } header
        && body(text[header.Length..]) is { } effects
            ? new TriggeredAbility(id, header.TrimEnd(' ', ','), TriggerType.OnDamagedCreatureDied, [], [], effects, text,
                [new TargetedItselfCondition()], needsOnBattlefield: true, step: "")
            : null;

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Contains(" this turn dies, ", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(line => Heads(definition.Name).Any(head => line.Trim().StartsWith(head, StringComparison.Ordinal)));

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDamagedCreatureDied, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [TargetedItselfCondition] }
        && Heads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } header
        && ExactTriggerBody.Matches(ability.Text[header.Length..], definition.Name, ability.Effects, deathLki: true);

    /// <summary>Remember that <paramref name="source"/> dealt damage to the creature <paramref name="target"/> this turn.</summary>
    internal static void Mark(MatchState state, CardInstanceId source, CardInstanceId target, int dealt)
    {
        if (dealt <= 0 || state.Cards.TryGet(source) is not { IsFaceDown: false } from
            || (!Has(state.Cards.GetDefinition(from.Id)) && !ZoneChangeReplacements.HasDamageSourceWatcher(state, source))
            || state.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Battlefield } creature
            || !MagicRules.HasCurrentType(state, target, MagicCardTypes.Creature)) return;
        var key = Key(source, state.TurnNumber);
        creature.TurnBound.RemoveAll(effect => effect.Kind == Marker && effect.ExpiresOnTurn <= state.TurnNumber);
        if (!creature.TurnBound.Any(effect => effect.Kind == Marker && effect.Keyword == key))
            creature.TurnBound.Add(new TurnBoundEffect(Marker, key, state.TurnNumber + 1));
    }

    /// <summary>The sources that dealt damage to this creature this turn.</summary>
    internal static CardInstanceId[] SourcesOf(MatchState state, CardInstance creature) => creature.TurnBound
        .Where(effect => effect.Kind == Marker && effect.Keyword is { } key && key.EndsWith("@" + state.TurnNumber.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        .Select(effect => long.TryParse(effect.Keyword![..effect.Keyword!.IndexOf('@')], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? new CardInstanceId(id) : CardInstanceId.None)
        .Where(id => id.IsValid).Distinct().ToArray();

    private static string Key(CardInstanceId source, int turn) =>
        string.Create(CultureInfo.InvariantCulture, $"{source.Value}@{turn}");
}
