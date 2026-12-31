// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public bool TryValidateSnapshotStack(IReadOnlyList<MatchSnapshot.SnapshotStackEntry> stack, out string? error)
    {
        error = null;
        if (stack is null)
        {
            error = "The Magic snapshot contains a null stack.";
            return false;
        }
        foreach (var entry in stack)
        {
            if (entry is null || ParseCardAbility(entry.AbilityJson) is not { } ability)
            {
                // Do not echo saved ability text, card identities or serialized effects.
                error = "The Magic snapshot contains an unreadable or ambiguous stack ability.";
                return false;
            }
            // Classify by the registered program, not by the saved label: a mislabeled activation
            // must not skip the phase and decision checks for a pending draw/discard.
            if (IsActivatedLootProgram(ability) && entry.Kind != StackItemKind.ActivatedAbility)
            {
                error = "The Magic snapshot contains an activated draw/discard ability with the wrong stack kind.";
                return false;
            }
            if (ability is ActivatedAbility && ModalSpells.ParseModeIds(ability.Id) is var (_, modeIndices)
                && !IsValidCapturedMode(entry, modeIndices))
            {
                error = "The Magic snapshot contains inconsistent modal spell selection data.";
                return false;
            }
            if (ability is MagicSplitSpellAbility face && !IsValidCapturedSplitFace(entry, face))
            {
                error = "The Magic snapshot contains inconsistent split-face selection data.";
                return false;
            }
            if (CrookOfCondemnationRecipe.IsSweep(ability) && !IsValidCapturedTargetlessActivation(entry))
            {
                error = "The Magic snapshot contains an invalid Crook of Condemnation sweep.";
                return false;
            }
            if (FoodTokenRecipe.IsActivation(ability) && !IsValidCapturedTargetlessActivation(entry))
            {
                error = "The Magic snapshot contains an invalid Food activation.";
                return false;
            }
            if (PaidTeamBoostRecipe.IsActivation(ability) && !IsValidCapturedTargetlessActivation(entry))
            {
                error = "The Magic snapshot contains an invalid team boost activation.";
                return false;
            }
            if (SelfFlyingRecipe.Source(ability) is not null && !IsValidCapturedTargetlessActivation(entry))
            {
                error = "The Magic snapshot contains an invalid flight activation.";
                return false;
            }
            if (CreatureEntryCountDrawRecipe.IsTokenActivation(ability) && !IsValidCapturedTargetlessActivation(entry))
            {
                error = "The Magic snapshot contains an invalid creature token activation.";
                return false;
            }
            if ((PublicTimedActivationRecipe.IsWell(ability) || PublicTimedActivationRecipe.IsMonger(ability)
                || PublicTimedActivationRecipe.IsScepter(ability))
                && !IsValidCapturedActivation(entry, ability.Targets.Count, canSuspend: PublicTimedActivationRecipe.IsScepter(ability)))
            {
                error = "The Magic snapshot contains an invalid timed activation.";
                return false;
            }
            if ((PublicLandAndGraveyardActivationRecipe.IsExcavation(ability) || PublicLandAndGraveyardActivationRecipe.IsRevel(ability))
                && !IsValidCapturedActivation(entry, 0, ability.Targets.Count))
            {
                error = "The Magic snapshot contains an invalid land-cost or graveyard-return activation.";
                return false;
            }
            if (ability is TriggeredAbility amountTrigger && EventAmount.Uses(amountTrigger) && !IsValidCapturedEventAmount(entry))
            {
                error = "The Magic snapshot contains an invalid captured event amount.";
                return false;
            }
            if (ability is TriggeredAbility deathTrigger && DeathLki.Uses(deathTrigger) && !IsValidCapturedDeathLki(entry))
            {
                error = "The Magic snapshot contains invalid captured death last-known data.";
                return false;
            }
            if (ability is TriggeredAbility { Effects: [ChosenTypeTopCardEffect] } upkeep
                && !IsValidCapturedUpkeep(entry, upkeep))
            {
                error = "The Magic snapshot contains invalid captured chosen-type upkeep data.";
                return false;
            }
        }
        return true;
    }

    private static bool IsValidCapturedTargetlessActivation(MatchSnapshot.SnapshotStackEntry entry) => IsValidCapturedActivation(entry, 0);

    private static bool IsValidCapturedActivation(MatchSnapshot.SnapshotStackEntry entry, int playerTargets, int cardTargets = 0,
        bool canSuspend = false)
    {
        try
        {
            var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return entry.Kind == StackItemKind.ActivatedAbility
                && plain is { Id.Value: > 0, Source.Value: > 0, Targets: { } cards, StackTargets.Count: 0, PlayerTargets: { } recipients,
                    ChosenModes.Count: 0 }
                && (canSuspend || plain.SuspendedDecisionId is null)
                && cards.Count == cardTargets && cards.All(card => card.IsValid)
                && recipients.Count == playerTargets && recipients.All(recipient => recipient.IsValid)
                && plain.Id.Value == entry.Ability && plain.Source.Value == entry.SourceCard && plain.Controller == entry.Controller;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsValidCapturedMode(MatchSnapshot.SnapshotStackEntry entry, int[]? indices)
    {
        if (indices is null) return false;
        try
        {
            var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            var expected = indices.Select(index => ModalSpells.ChoicePrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture))
                .OrderBy(choice => choice, StringComparer.Ordinal).ToArray();
            return entry.Kind == StackItemKind.Spell && plain is not null
                && plain.Id.Value > 0 && plain.Id.Value == entry.Ability
                && plain.Source.Value > 0 && plain.Source.Value == entry.SourceCard && plain.Controller == entry.Controller
                && plain.ChosenModes is { } announced
                && announced.Where(choice => !ModalSpells.IsBesideModes(choice)).ToArray() is var chosen && chosen.Length == expected.Length
                && chosen.OrderBy(choice => choice, StringComparer.Ordinal).SequenceEqual(expected);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsValidCapturedSplitFace(MatchSnapshot.SnapshotStackEntry entry, MagicSplitSpellAbility face)
    {
        try
        {
            var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return entry.Kind == StackItemKind.Spell && plain is not null
                && plain.Id.Value > 0 && plain.Id.Value == entry.Ability
                && plain.Source.Value > 0 && plain.Source.Value == entry.SourceCard && plain.Controller == entry.Controller
                && plain.ChosenModes is { Count: 1 } && (plain.ChosenModes[0] == face.Choice
                    || face.Id.EndsWith(":face:0+1", StringComparison.Ordinal) && plain.ChosenModes[0] == MagicCardPool.SplitFuseChoice);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsValidCapturedEventAmount(MatchSnapshot.SnapshotStackEntry entry)
    {
        try
        {
            var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return entry.Kind == StackItemKind.TriggeredAbility && plain is not null && plain.Id.Value > 0 && plain.Id.Value == entry.Ability
                && plain.Source.Value == entry.SourceCard && plain.Controller == entry.Controller && EventAmount.IsValid(plain.ChosenModes);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsValidCapturedDeathLki(MatchSnapshot.SnapshotStackEntry entry)
    {
        try
        {
            var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return entry.Kind == StackItemKind.TriggeredAbility && plain is not null && plain.Id.Value > 0 && plain.Id.Value == entry.Ability
                && plain.Source.Value > 0 && plain.Source.Value == entry.SourceCard && plain.Controller == entry.Controller
                && DeathLki.IsValid(plain.ChosenModes) && plain.EventController is { Player.IsValid: true, Object.IsValid: true };
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsValidCapturedUpkeep(MatchSnapshot.SnapshotStackEntry entry, TriggeredAbility ability)
    {
        try
        {
            // Use the same public Core value reader before RestoreState can clear the destination.
            // A missing/null captured choice is not the valid single empty-string no-choice case.
            var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return ChosenTypeTopCardEffect.Supports(ability) && entry.Kind == StackItemKind.TriggeredAbility
                && plain is not null && plain.Id.Value > 0 && plain.Id.Value == entry.Ability
                && plain.Source.Value > 0 && plain.Source.Value == entry.SourceCard && plain.Controller == entry.Controller
                && plain.Targets is { Count: 0 } && plain.StackTargets is { Count: 0 } && plain.PlayerTargets is { Count: 0 }
                && ChosenTypeTopCardRequest.HasCapturedType(plain.ChosenModes);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
