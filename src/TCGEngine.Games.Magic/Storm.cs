// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Storm (CR 702.40a): "When you cast this spell, copy it for each spell cast before it this turn. You may choose new targets for the
/// copies." A cast trigger bound to the spell (like Cascade); the number of spells cast before it is recorded on the card as it is
/// cast, and the trigger's resolution puts that many copies of the spell on the stack (MagicRules.PushSpellCopy, CR 707.10). The copies
/// keep the original's targets (choosing new targets is optional). A storm spell that has already left the stack is not copied.
/// </summary>
internal static partial class Storm
{
    internal const string CountPrefix = "magic.storm-count:";

    [GeneratedRegex(@"\AStorm(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static TriggeredAbility Ability(string cardId, string text) =>
        new($"{cardId}:storm", "Storm", TriggerType.OnSpellCast, [], [], [new StormCopyEffect()], text,
            [new SelfCastOnlyCondition()], needsOnBattlefield: false, step: "");

    /// <summary>Ral, Crackling Wit's emblem text: "Instant and sorcery spells you cast have storm."</summary>
    internal const string EmblemGrantText = "Instant and sorcery spells you cast have storm.";

    internal static bool IsStorm(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnSpellCast, Effects: [StormCopyEffect], Conditions: [SelfCastOnlyCondition], Targets.Count: 0 };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsStorm(ability) && (definition.OracleText.Split('$').Any(field => IsLine(field) && field.Trim() == ability.Text)
            // The emblem-granted storm (CR 702.40 via CR 114) has no printed line on the spell.
            || ability.Text == EmblemGrantText);

    /// <summary>Whether the player's command-zone emblems grant storm to their instant and sorcery spells.</summary>
    internal static bool HasEmblemGrant(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.CommandZone, player)).Order
            .Select(id => state.Cards.GetDefinition(id))
            .Any(definition => Emblems.IsEmblem(definition) && definition.OracleText.Trim() == EmblemGrantText);

    internal static string Count(int count) => CountPrefix + count.ToString(CultureInfo.InvariantCulture);

    internal static int CountOf(CardInstance card) => card.Tags.FirstOrDefault(tag => tag.StartsWith(CountPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[CountPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;
}

/// <summary>
/// Replicate {cost} (CR 702.56): "When you cast this spell, copy it for each time you paid its replicate cost. You may choose new
/// targets for the copies." The payments are the multikicker offers (Multikicker reads the replicate line and records the count on
/// the spell); the cast trigger copies the spell that many times (keeping its targets, a permitted choice).
/// </summary>
internal static class Replicate
{
    internal static TriggeredAbility Ability(string cardId, string text) =>
        new($"{cardId}:replicate", "Replicate", TriggerType.OnSpellCast, [], [], [new ReplicateCopyEffect()], text,
            [new SelfCastOnlyCondition()], needsOnBattlefield: false, step: "");

    internal static bool IsReplicate(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnSpellCast, Effects: [ReplicateCopyEffect], Conditions: [SelfCastOnlyCondition], Targets.Count: 0 };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsReplicate(ability) && definition.OracleText.Split('$').Any(field => Multikicker.IsReplicateLine(field) && field.Trim() == ability.Text);
}

internal sealed class ReplicateCopyEffect : EffectComponent
{
    public override string Id => "replicate-copy";
    public override string Describe() => "copy this spell for each time its replicate cost was paid";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Replicate copies are put on the stack by the Magic rules module.");
}

internal sealed class StormCopyEffect : EffectComponent
{
    public override string Id => "storm-copy";
    public override string Describe() => "copy this spell for each spell cast before it this turn";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Storm copies are put on the stack by the Magic rules module.");
}

/// <summary>"Copy target instant or sorcery spell. You may choose new targets for the copy." (the copy keeps the original's targets).</summary>
internal sealed class CopyTargetSpellEffect : EffectComponent
{
    public override string Id => "copy-target-spell";
    public override string Describe() => "copy target instant or sorcery spell";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Spell copies are put on the stack by the Magic rules module.");
}

public sealed partial class MagicRules
{
    private void BindStorm(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Stack, IsFaceDown: false } cast
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is not { } spell) return;
        var abilities = _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card)).Where(Storm.IsStorm).ToArray();
        // Ral's emblem: instant and sorcery spells you cast have storm.
        if (abilities.Length == 0 && Storm.HasEmblemGrant(state, spell.Controller)
            && (state.Cards.GetDefinition(card).HasType(MagicCardTypes.Instant)
                || state.Cards.GetDefinition(card).HasType(MagicCardTypes.Sorcery)))
            abilities = [Storm.Ability(card.ToString(), Storm.EmblemGrantText)];
        if (abilities.Length == 0) return;
        // Recorded before this cast is counted: every spell cast before it this turn, by any player.
        cast.Tags.RemoveWhere(tag => tag.StartsWith(Storm.CountPrefix, StringComparison.Ordinal));
        cast.Tags.Add(Storm.Count(SpellCastCounts.AllThisTurn(state, state.TurnNumber)));
        foreach (var ability in abilities)
        {
            var pending = _triggers.BindSelfCast(spell, ability);
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: Storm");
        }
    }

    private void BindReplicate(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Stack, IsFaceDown: false } cast || Multikicker.TimesOf(cast) == 0
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is not { } spell) return;
        foreach (var ability in _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card)).Where(Replicate.IsReplicate))
        {
            var pending = _triggers.BindSelfCast(spell, ability);
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: Replicate");
        }
    }

    private void CopyReplicatedSpell(EffectContext context)
    {
        var state = context.State;
        if (state.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Stack } card
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card.Id) is not { } original)
        {
            context.Log("The replicated spell is no longer on the stack; nothing is copied.");
            return;
        }
        var count = Multikicker.TimesOf(card);
        for (var copy = 0; copy < count; copy++) PushSpellCopy(state, original, context.Controller, context.Runtime);
        context.Log($"Replicate copies {MagicCardNames.Name(context, card)} {count} time(s).");
    }

    private void CopyStormSpell(EffectContext context)
    {
        var state = context.State;
        if (state.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Stack } card
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card.Id) is not { } original)
        {
            context.Log("The storm spell is no longer on the stack; nothing is copied.");
            return;
        }
        var count = Storm.CountOf(card);
        for (var copy = 0; copy < count; copy++) PushSpellCopy(state, original, context.Controller, context.Runtime);
        context.Log($"Storm copies {MagicCardNames.Name(context, card)} {count} time(s).");
    }

    // "copy that spell": the spell whose casting triggered the ability (its card is the event object, EventPlayer).
    private void CopyEventSpell(EffectContext context, bool newTargets = true)
    {
        if (context.Resolution.EventController is not { Object: var spellCard } || !spellCard.IsValid
            || context.State.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && !entry.Countered && entry.SourceCard == spellCard) is not { } original)
        {
            context.Log("That spell is no longer on the stack; nothing is copied.");
            return;
        }
        PushSpellCopy(context.State, original, context.Controller, context.Runtime, askNewTargets: newTargets);
        context.Log($"{context.Controller} copies {original.Description}.");
    }

    private void CopyTargetedSpell(EffectContext context)
    {
        if (context.StackTargetOrNull(0) is not { Kind: StackItemKind.Spell, Countered: false } target || IsCopiedChannel(target)) return;
        PushSpellCopy(context.State, target, context.Controller, context.Runtime);
    }
}

/// <summary>
/// "copy that spell" / "copy it" in a cast trigger's body (CR 707.10): a copy of the spell whose casting triggered the
/// ability, with its modes and targets. With the following "You may choose new targets for the copy." its controller is asked
/// (MagicRules.CopyTargets.cs); without it (Reflections of Littjara) the copy keeps the targets. The spell's card is the event
/// object, carried as the resolution's EventController.
/// </summary>
internal sealed class CopyEventSpellEffect(bool newTargets = true) : EffectComponent, IEventPlayerEffect
{
    internal bool NewTargets { get; } = newTargets;
    public override string Id => NewTargets ? "copy-event-spell" : "copy-event-spell-same-targets";
    public override string Describe() => "copy that spell";
    // MagicRules.ExecuteResolutionEffects performs it (CopyEventSpell); resolved outside it there is nothing to copy.
    public override void Resolve(EffectContext context) { }
}
