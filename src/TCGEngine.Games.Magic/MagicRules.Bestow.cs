// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private ActionResult? ValidateBestowAnnouncement(MatchState state, PlayCardAction cast, CardDefinition definition, out bool bestow)
    {
        bestow = BestowRecipe.IsChoice(cast.ChosenModes);
        if (!BestowRecipe.Knows(definition))
            return cast.ChosenModes.Any(choice => choice == BestowRecipe.Choice)
                ? ActionResult.Rejected("This spell has no supported bestow program.") : null;
        if (!BestowRecipe.Accept(_pool, definition) || !bestow && cast.ChosenModes.Count != 0
            || cast.ChosenCostCards.Count != 0)
            return ActionResult.Rejected("Choose a normal cast or the complete printed bestow alternative.");
        if (bestow && (cast.Targets is not [var host] || cast.StackTargets.Count != 0 || cast.PlayerTargets.Count != 0
            || !AuraAttachment.CanTargetHost(state, cast.Player, host, definition, Teams)))
            return ActionResult.Rejected("Bestow requires exactly one legal creature target.");
        return null;
    }

    private IEnumerable<LegalAction> GetBestowCastActions(MatchState state, PlayerId player, CardInstanceId id, CardDefinition definition)
    {
        foreach (var target in EnumerateTargetCombinations(state, [MagicTargets.Creature], Teams, id))
        {
            var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [BestowRecipe.Choice], Targets = target.Cards };
            if (Validate(state, cast).Accepted)
                yield return new LegalAction(cast, "Bestow " + definition.Name, definition.Name);
        }
    }

    private static bool IsBestowSpell(StackEntry entry, CardDefinition definition) => entry.Kind == StackItemKind.Spell
        && entry.Resolution.Ability.Id == definition.Id + BestowRecipe.AbilitySuffix
        && BestowRecipe.IsChoice(entry.Resolution.ChosenModes);

    // The cast announcement persists in the resolution; the battlefield form persists in
    // the attachment itself. Neither state can leak into the next incarnation of the card.
    private static bool IsBestowedAura(MatchState state, CardInstance card)
    {
        if (card.IsFaceDown || card.Zone.Kind is not (ZoneKind.Battlefield or ZoneKind.Stack)
            || card.Zone.Kind == ZoneKind.Battlefield && card.AttachedTo is null) return false;
        var definition = state.Cards.GetDefinition(card.Id);
        if (BestowRecipe.Read(definition) is null) return false;
        // The link is also available in the synchronous attach-to-entry transition after pop.
        return card.AttachedTo is not null
            || state.Stack.Any(entry => entry.SourceCard == card.Id && IsBestowSpell(entry, definition));
    }

    internal static BestowRecipe.Program? ActiveBestowAttachment(MatchState state, CardInstance source) =>
        source is { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield, AttachedTo: not null }
        && BestowRecipe.Read(state.Cards.GetDefinition(source.Id)) is { } bestow
        && AuraAttachment.HasLegalHost(state, source) ? bestow : null;

    private bool TryResolveBestow(MatchState state, CardInstance card, StackEntry entry, IEffectRuntime runtime)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        if (!IsBestowSpell(entry, definition)) return false;
        if (card.Zone.Kind == ZoneKind.Stack && entry.Resolution.Targets is [var target]
            && AuraTargetsHoldTheirIncarnation(entry.Resolution)
            && AuraAttachment.CanTargetHost(state, entry.Controller, target, definition, Teams))
        {
            // The ordinary Aura attach effect writes the link before permanent entry is published.
            ExecuteResolutionEffects(entry.Resolution.Ability.Effects, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        }
        else
        {
            // Bestow's exception to fizzling: the spell stops being an Aura and enters normally.
            runtime.Log($"'{entry.Description}' lost its legal target and resolves as a creature.");
            CompleteResolution(state, entry, runtime);
        }
        return true;
    }

    private bool TryValidateSavedBestow(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        CardDefinition definition)
    {
        if (!BestowRecipe.Accept(_pool, definition)) return false;
        try
        {
            var resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            var id = new AbilityInstanceId(entry.Ability);
            return HasSingleLockedCardTarget(entry, id, StackItemKind.Spell, requireSourceBinding: false, allowSuspension: false)
                && resolution is not null && resolution.Source.Value == entry.SourceCard && resolution.Controller == entry.Controller
                && BestowRecipe.IsChoice(resolution.ChosenModes) && resolution.SuspendedDecisionId is null
                && HasSavedEntrySource(state, entry.SourceCard, definition.Id)
                && state.Cards.Any(card => card.Id == entry.SourceCard && card.Zone == ZoneId.Stack && card.AttachedTo is null)
                && state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 0))
                && !state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 1));
        }
        catch (JsonException) { return false; }
    }
}
