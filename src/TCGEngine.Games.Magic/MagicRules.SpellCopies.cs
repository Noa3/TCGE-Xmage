// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string ChannelCopyId = "magic.fork.copy.channel";
    private const string ChannelCopyLabel = "Channel (red spell copy)";
    private static readonly string[] ChannelCopyTypes = [MagicCardTypes.Sorcery];

    private static bool IsChannelCopyProgram(ICardAbility? ability) => ability?.Id == ChannelCopyId;
    internal static bool IsCopiedChannel(StackEntry entry) => entry.Kind == StackItemKind.Spell
        && entry.SourceCard == CardInstanceId.None && IsChannelCopyProgram(entry.Resolution.Ability);

    private ActivatedAbility? ChannelCopyProgram() => _pool.Find(ChannelRecipe.Printing) is { } definition
        && ChannelRecipe.HasBoundProgram(_pool, definition) && ForkRecipe.HasBoundProgram(_pool)
        && _pool.AsSpellAbility(definition) is ActivatedAbility original
        ? new(ChannelCopyId, original.Name, original.Costs, original.Targets, original.Effects, original.Text) : null;

    private ICardAbility? ParseChannelCopy(string text) => ChannelCopyProgram() is { } program && program.Text == text
        ? program : null;

    private void CopyChannelSpell(EffectContext context, StackEntry fork)
    {
        var state = context.State;
        if (fork.Kind != StackItemKind.Spell || !ForkRecipe.IsProgram(fork.Resolution.Ability)
            || state.Cards.TryGet(fork.SourceCard) is not { DefinitionId: ForkRecipe.Printing, Zone.Kind: ZoneKind.Stack }
            || context.StackTargetOrNull(0) is not { Countered: false } target
            || !IsCopiedChannel(target) && !ChannelRecipe.IsProgram(target.Resolution.Ability)
            || ChannelCopyProgram() is not { } copyProgram) return;

        // CR 707.10: a copy is a new spell on the stack, not a cast or a physical card.
        var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), copyProgram,
            CardInstanceId.None, fork.Controller, [], []);
        var copy = new StackEntry(new StackItemId(_nextStackId++), CardInstanceId.None, resolution.Id,
            ChannelCopyLabel, fork.Controller, resolution);
        state.PushStack(copy);
        context.Runtime.Emit(new StackItemPushedEvent(copy.Id, copy.Description));
    }

    internal static IReadOnlyList<string>? StackSpellTypes(MatchState state, StackEntry entry)
    {
        if (entry.Kind != StackItemKind.Spell) return null;
        if (IsCopiedChannel(entry)) return ChannelCopyTypes;
        // A copy has the copiable values of the spell it copies (CR 707.2): the original card's printed types.
        if (IsSpellCopy(entry))
            return state.Cards.TryGet(entry.Resolution.Source) is { } original ? state.Cards.GetDefinition(original.Id).Types : null;
        return state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack }
            ? CurrentTypeSymbols(state, entry.SourceCard) : null;
    }

    internal static bool StackSpellHasColor(MatchState state, StackEntry entry, string color)
    {
        // Fork's copy is red instead of the original's colors (CR 707.10 as modified).
        if (entry.Resolution.ChosenModes?.Contains(ForkRecipe.RedCopyMode) == true)
            return color.Equals("red", StringComparison.OrdinalIgnoreCase);
        return IsCopiedChannel(entry) ? color.Equals("red", StringComparison.OrdinalIgnoreCase)
            : IsSpellCopy(entry) ? state.Cards.TryGet(entry.Resolution.Source) is { } original
                && state.Cards.GetDefinition(original.Id).ManaColors.Contains(color, StringComparer.OrdinalIgnoreCase)
            : entry.Kind == StackItemKind.Spell && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack }
                && HasCurrentColor(state, entry.SourceCard, color);
    }

    /// <summary>Fork's general copy target: an instant or sorcery spell (or a copy of one) on the stack.</summary>
    internal static bool IsForkLegalCopyTarget(MatchState state, StackEntry entry) =>
        entry is { Kind: StackItemKind.Spell, Countered: false }
        && (IsSpellCopy(entry) || state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } card
            && (HasCurrentType(state, card.Id, MagicCardTypes.Instant) || HasCurrentType(state, card.Id, MagicCardTypes.Sorcery)));

    // Fork: copy the targeted spell as a red spell. The Alpha printing copying the bounded
    // Channel program keeps its exact slice; every other copy goes through PushSpellCopy.
    private void CopyForkSpell(EffectContext context, StackEntry fork)
    {
        if (context.StackTargetOrNull(0) is not { Kind: StackItemKind.Spell, Countered: false } target) return;
        var state = context.State;
        var channelTarget = IsCopiedChannel(target)
            || state.Cards.TryGet(target.SourceCard) is { DefinitionId: ChannelRecipe.Printing, Zone.Kind: ZoneKind.Stack, IsFaceDown: false } channelCard
                && ChannelRecipe.IsProgram(target.Resolution.Ability);
        if (channelTarget && state.Cards.TryGet(fork.SourceCard) is { DefinitionId: ForkRecipe.Printing })
        {
            CopyChannelSpell(context, fork);
            return;
        }
        PushSpellCopy(state, target, context.Controller, context.Runtime, redCopy: true);
        context.Log($"{context.Controller} copies {target.Description} as a red spell.");
    }

    /// <summary>A cardless copy of a spell (CR 707.10): its resolution names the copied card as its source; it is not cast.</summary>
    internal static bool IsSpellCopy(StackEntry entry) => entry.Kind == StackItemKind.Spell && entry.SourceCard == CardInstanceId.None
        && entry.Resolution.Source.IsValid && !IsChannelCopyProgram(entry.Resolution.Ability);

    /// <summary>The card a spell entry is, or the card its copy copies.</summary>
    internal static CardInstanceId SpellCardOf(StackEntry entry) => IsSpellCopy(entry) ? entry.Resolution.Source : entry.SourceCard;

    // CR 707.10: the copy is put on the stack (not cast) with the original's mode, X and kicker choices and its targets.
    // Unless the caller asks itself (Wild Ricochet), its controller may then choose new targets for it (MagicRules.CopyTargets.cs).
    private void PushSpellCopy(MatchState state, StackEntry original, PlayerId controller, IEffectRuntime runtime, bool redCopy = false,
        ICardAbility? abilityOverride = null, bool askNewTargets = true)
    {
        var source = original.Resolution;
        var modes = redCopy
            ? (source.ChosenModes is { } existing ? [.. existing, ForkRecipe.RedCopyMode] : new[] { ForkRecipe.RedCopyMode })
            : source.ChosenModes;
        var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), abilityOverride ?? source.Ability, SpellCardOf(original), controller,
            source.Targets, modes, source.StackTargets, source.PlayerTargets);
        var copy = new StackEntry(new StackItemId(_nextStackId++), CardInstanceId.None, resolution.Id,
            original.Description.StartsWith("Copy of ", StringComparison.Ordinal) ? original.Description : "Copy of " + original.Description,
            controller, resolution);
        state.PushStack(copy);
        runtime.Emit(new StackItemPushedEvent(copy.Id, copy.Description));
        if (askNewTargets) AwaitNewTargets(copy);
        CollectCopyTriggers(state, copy, runtime);
    }

    // Magecraft ("Whenever you cast or copy an instant or sorcery spell"): a copy raises the triggers whose printed line names copying.
    private void CollectCopyTriggers(MatchState state, StackEntry copy, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(copy.Resolution.Source) is not { } original) return;
        var definition = state.Cards.GetDefinition(original.Id);
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return;
        foreach (var pending in Collect(state, runtime, TriggerType.OnSpellCast, $"{copy.Controller} copied {definition.Name}", [original.Id]))
        {
            if (pending.Controller != copy.Controller || state.Cards.TryGet(pending.Source) is not { } watcher
                || !NamesCopying(state.Cards.GetDefinition(watcher.Id), pending.Ability)) continue;
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }

    private static bool NamesCopying(CardDefinition definition, TriggeredAbility ability)
    {
        // A magecraft line read through the generic trigger head carries its printed text (Archmage Emeritus).
        if (ability.Text?.Contains("Whenever you cast or copy an instant or sorcery spell, ", StringComparison.Ordinal) == true
            && definition.OracleText.Split('$').Any(field => field.Contains(ability.Text, StringComparison.Ordinal))) return true;
        var at = ability.Id.LastIndexOf(":event", StringComparison.Ordinal);
        if (at < 0 || !int.TryParse(ability.Id[(at + ":event".Length)..], NumberStyles.None, CultureInfo.InvariantCulture, out var index)) return false;
        var fields = definition.OracleText.Split('$');
        return index < fields.Length && fields[index].Contains("Whenever you cast or copy an instant or sorcery spell, ", StringComparison.Ordinal);
    }

    internal static (int Power, int Toughness)? StackCreatureSpellStats(MatchState state, StackEntry entry)
    {
        if (entry is not { Kind: StackItemKind.Spell, Countered: false }
            || state.Cards.TryGet(entry.SourceCard) is not { Zone.Kind: ZoneKind.Stack } card
            || !HasCurrentType(state, card.Id, MagicCardTypes.Creature)) return null;
        if (card.IsFaceDown) return (2, 2);
        var definition = state.Cards.GetDefinition(card.Id);
        // A creature spell has its characteristic-defining abilities, but is not a permanent.
        // In particular, X counters that would be placed on entry do not exist yet.
        return CharacteristicBase(state, card, definition) ?? (definition.Stats.Power, definition.Stats.Toughness);
    }

    private bool TryValidateCopiedChannelStack(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid cardless spell copy.";
        foreach (var entry in state.Stack)
        {
            var ability = ParseCardAbility(entry.AbilityJson);
            if (!IsChannelCopyProgram(ability) && (entry.Kind != StackItemKind.Spell || entry.SourceCard != 0)) continue;
            if (!IsChannelCopyProgram(ability))
            {
                // A copy of a spell: the program of the copied card's definition, its source a card of the snapshot.
                ResolutionSerializer.PlainResolution? copied;
                try { copied = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default); }
                catch (JsonException) { return false; }
                if (ability is not ActivatedAbility program || copied is null || copied.Id.Value != entry.Ability
                    || copied.Controller != entry.Controller || copied.SuspendedDecisionId is not null
                    || state.Cards.FirstOrDefault(card => card.Id == copied.Source.Value) is not { } original
                    || _pool.Find(original.DefinitionId) is not { } copiedDefinition || !_pool.HasSpell(copiedDefinition.Id)
                    || _pool.AsSpellAbility(copiedDefinition).Id != program.Id
                    || !entry.Description.StartsWith("Copy of ", StringComparison.Ordinal)
                    || entry.Id <= 0 || entry.Id >= state.ModuleCounters.GetValueOrDefault(StackCounter)
                    || entry.Ability <= 0 || entry.Ability >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                    || !state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    || state.Stack.Count(other => other.Id == entry.Id || other.Ability == entry.Ability) != 1)
                    return false;
                continue;
            }
            ResolutionSerializer.PlainResolution? resolution;
            try { resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default); }
            catch (JsonException) { return false; }
            if (IsChannelCopyProgram(ability) && entry.Kind == StackItemKind.Spell && entry.SourceCard == 0
                && entry.Description == ChannelCopyLabel && entry.Id > 0 && entry.Id < state.ModuleCounters.GetValueOrDefault(StackCounter)
                && entry.Ability > 0 && entry.Ability < state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                && state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                && state.Stack.Count(other => other.Id == entry.Id || other.Ability == entry.Ability) == 1
                && resolution is { Source.Value: 0, Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0,
                    ChosenModes.Count: 0, Log.Count: 0, SuspendedDecisionId: null, EventController: null, TriggerObject: null }
                && resolution.Id.Value == entry.Ability && resolution.Controller == entry.Controller) continue;
            return false;
        }
        error = null;
        return true;
    }
}
