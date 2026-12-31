// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When that mana is spent to cast a creature spell that shares a creature type with your
/// commander, scry 1." (Path of Ancestry): Path's identity mana is produced into a
/// source-tagged restricted pool (AddCommanderIdentityManaEffect), so the cast records the
/// tag among its spent restrictions (SpentManaEntry); this watcher triggers when that tag
/// paid for a creature spell of a type the caster's commander has.
/// </summary>
internal static class PathManaTriggers
{
    internal const string Rider = "When that mana is spent to cast a creature spell that shares a creature type with your commander, scry 1.";

    internal static bool IsTaggedSource(CardDefinition definition) =>
        definition.OracleText.Contains(Rider, StringComparison.Ordinal)
        || definition.OracleText.Contains("If you spend this mana to cast your commander", StringComparison.Ordinal);

    /// <summary>Opal Palace's rider sentence fragment: its tagged mana read at the commander's entry.</summary>
    internal const string OpalRiderFragment = "If you spend this mana to cast your commander";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        var trimmed = text.Trim();
        if (trimmed != Rider && !trimmed.EndsWith(" " + Rider, StringComparison.Ordinal)) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", "When that mana is spent to cast a creature spell",
            TriggerType.OnSpellCast, [], [], [new ScryChoiceEffect(1)], trimmed,
            [new SpellCasterCondition(SpellCastWatcher.You), new PathManaSpentCondition()],
            needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnSpellCast, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Effects: [ScryChoiceEffect] }
        && ability.Conditions.Count == 2
        && ability.Conditions[0] is SpellCasterCondition { Watcher: SpellCastWatcher.You }
        && ability.Conditions[1] is PathManaSpentCondition
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, 0) is { } again
        && again.Effects.Count == ability.Effects.Count
        && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
}

/// <summary>"Mana from this source (tagged at production) was spent on this creature spell,
/// which shares a creature type with the caster's commander."</summary>
internal sealed class PathManaSpentCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) =>
        context.Resolution.EventController?.Object is { } spell && Matches(context.State, spell, context.Resolution.Source);

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects is [var spell] && Matches(context.State, spell, context.Resolution.Source);

    private static bool Matches(MatchState state, CardInstanceId spell, CardInstanceId pathSource)
    {
        if (state.Cards.TryGet(spell) is not { } card) return false;
        var tag = FormattableString.Invariant($"{CommanderManaIdentity.SpentFromPrefix}{pathSource.Value}");
        if (!SpentManaEntry.RecordedRestrictions(card).Contains(tag, StringComparer.Ordinal)) return false;
        var definition = state.Cards.GetDefinition(spell);
        if (!definition.HasType(MagicCardTypes.Creature)) return false;
        // "shares a creature type with your commander": either of two commanders (CR 702.124d).
        foreach (var commanderId in CommanderManaIdentity.CommanderCards(state, card.Controller))
        {
            if (state.Cards.TryGet(new CardInstanceId(commanderId)) is not { } commander) continue;
            var commanderTypes = CreatureTypes.Read(state.Cards.GetDefinition(commander.Id).Types);
            if (definition.HasKeyword(MagicKeywords.Changeling) && commanderTypes.Count > 0) return true;
            if (CreatureTypes.Read(definition.Types).Any(type => commanderTypes.Contains(type))) return true;
            // Legacy printings carry types the current CR list retired (Isamaru's Hound): the
            // printed words themselves still name the shared type.
            if (RawTypeWords(definition.Types).Intersect(RawTypeWords(state.Cards.GetDefinition(commander.Id).Types),
                    StringComparer.OrdinalIgnoreCase).Any()) return true;
        }
        return false;
    }

    private static IEnumerable<string> RawTypeWords(IEnumerable<string> types) =>
        types.SelectMany(field => field.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(word => word is not ("Legendary" or "Creature" or "Artifact" or "Enchantment" or "Instant"
                or "Sorcery" or "Planeswalker" or "Land" or "Battle" or "-"));

    public string Describe() => "that mana was spent to cast it";
}
