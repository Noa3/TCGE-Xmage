// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCardPool
{
    private readonly HashSet<string> _importedTriggeredCards = new(StringComparer.Ordinal);
    private readonly HashSet<string> _incompleteImportedTriggerText = new(StringComparer.Ordinal);

    internal void RecordImportedTriggerAvailability(CardDefinition definition, OracleInterpreter.Result read, bool manifestApplied = false)
    {
        // A wholly unread intervening-if self-entry line has no TriggeredAbility to discover.
        // Refuse this bounded family instead of casting the permanent with a missing ability.
        var unreadEntryIf = !manifestApplied && read.Unreadable.Any(OracleInterpreter.IsConditionalEntryCandidate);
        if (RoyalEntryRecipe.Knows(definition.Name) && (GetAbilities(definition) is not [TriggeredAbility royal] || !RoyalEntryRecipe.Supports(definition, royal)))
        {
            _importedTriggeredCards.Add(definition.Id);
            _incompleteImportedTriggerText.Add(definition.Id);
            return;
        }
        // The shared draw reader also handles death, cast and step triggers. Removing an unread
        // optional body must not remove the cast veto on any of those sibling paths.
        var unreadDrawTrigger = !manifestApplied && read.Unreadable.Any(OracleInterpreter.IsDrawTriggerCandidate);
        // A known whole targeted-entry program must not fall back to an empty permanent cast,
        // even when malformed metadata or an unread sentence produced no trigger at all.
        var knownEntryProgram = EntryGraveyardReturnRecipe.Knows(definition.Name) || EntryDestructionRecipe.Knows(definition.Name)
            || EntryBounceRecipe.Knows(definition.Name);
        // An unnamed destroy/bounce entry line is complete when the generic single-target reader re-reads one of its triggers.
        var unreadEntryReturn = knownEntryProgram
                ? GetAbilities(definition) is not [TriggeredAbility entryReturn] || !TargetedEntryPrograms.Supports(definition, entryReturn)
                : (EntryDestructionRecipe.IsCandidate(definition) || EntryBounceRecipe.IsCandidate(definition))
                  && !GetAbilities(definition).OfType<TriggeredAbility>().Any(trigger => trigger.Trigger == TriggerType.OnEnterBattlefield
                      && (TargetedEntryPrograms.Supports(definition, trigger) || TargetedTriggerBody.Supports(definition, trigger)));
        var unreadEntryLife = FixedEntryLifeGainRecipe.Knows(definition.Name)
                && (GetAbilities(definition) is not [TriggeredAbility life]
                    || !FixedEntryLifeGainRecipe.Supports(definition, life))
            || !manifestApplied && read.Unreadable.Any(line => FixedEntryLifeGainRecipe.IsCandidate(definition.Name, line));
        var unreadEntryGainLand = (EntryGainDualLandRecipe.Knows(definition.Name)
            && !EntryGainDualLandRecipe.Accept(this, definition))
            || (TwoLifeEntryLandRecipe.Knows(definition.Name) && !TwoLifeEntryLandRecipe.Accept(this, definition));
        var unreadPlayerTargetLand = (definition.Name == PiranhaMarshRecipe.Name && !PiranhaMarshRecipe.Accept(this, definition))
            || (definition.Name == BojukaBogRecipe.Name && !BojukaBogRecipe.Accept(this, definition))
            || (definition.Name == GontiRecipe.Name && !GontiRecipe.Accept(this, definition))
            || ((definition.Name is NettlingImpRecipe.ImpName or NettlingImpRecipe.NorrittName) && !NettlingImpRecipe.Accept(this, definition))
            || (definition.Name == OathOfDruidsRecipe.Name && !OathOfDruidsRecipe.Accept(this, definition))
            || (ThunderJunctionDesertRecipe.Knows(definition.Name) && !ThunderJunctionDesertRecipe.Accept(this, definition));
        var unreadCombatLand = EntryCombatLandRecipe.Knows(definition.Name) && !EntryCombatLandRecipe.Accept(this, definition);
        var unreadEntryObligationLand = (EntryBounceManaLandRecipe.Knows(definition.Name)
            && !EntryBounceManaLandRecipe.Accept(this, definition))
            || (EntryPaymentLandRecipe.Knows(definition.Name) && !EntryPaymentLandRecipe.Accept(this, definition));
        var unreadEntryScryLand = EntryScryManaLandRecipe.Knows(definition.Name)
            && !EntryScryManaLandRecipe.Accept(this, definition);
        var unreadEntryScry = EntryScryRecipe.Knows(definition.Name)
                && (GetAbilities(definition) is not [TriggeredAbility scry]
                    || !EntryScryRecipe.Supports(definition, scry))
            || !manifestApplied && read.Unreadable.Any(line => EntryScryRecipe.IsCandidate(definition.Name, line));
        var unreadCreatureAdjustment = EntryCreatureAdjustmentRecipe.Knows(definition.Name)
            && !EntryCreatureAdjustmentRecipe.Accept(this, definition);
        var unreadTeamBoost = EntryTeamBoostRecipe.Knows(definition.Name) && !EntryTeamBoostRecipe.Accept(this, definition);
        var unreadSimpleEntry = (EntrySelfMillRecipe.Knows(definition.Name) && !EntrySelfMillRecipe.Accept(this, definition))
            || (EntrySurveilOneCreatureRecipe.Knows(definition.Name) && !EntrySurveilOneCreatureRecipe.Accept(this, definition))
            || (EntrySeekRecipe.Knows(definition.Name) && !EntrySeekRecipe.Accept(this, definition))
            || (EntryPlayerMillRecipe.Knows(definition.Name) && !EntryPlayerMillRecipe.Accept(this, definition))
            || (EntryLifeChangeRecipe.Knows(definition.Name) && !EntryLifeChangeRecipe.Accept(this, definition))
            || (EntryLifeDrawRecipe.IsCandidate(definition.Name, definition.SetCode) && !EntryLifeDrawRecipe.Accept(this, definition))
            || (EntryLootRecipe.Knows(definition.Name) && !EntryLootRecipe.Accept(this, definition))
            || (EntryRummageRecipe.Knows(definition.Name) && !EntryRummageRecipe.Accept(this, definition))
            || (EntryExploreRecipe.Knows(definition.Name) && !EntryExploreRecipe.Accept(this, definition))
            || (EntryOtherCreatureCountersRecipe.Knows(definition.Name) && !EntryOtherCreatureCountersRecipe.Accept(this, definition))
            || (EntryGroupUntapRecipe.Knows(definition.Name) && !EntryGroupUntapRecipe.Accept(this, definition));
        var unreadEntryOneDamage = EntryOneDamageRecipe.Knows(definition.Name) && !EntryOneDamageRecipe.Accept(this, definition);
        var unreadAttackPump = AttackSelfPumpRecipe.Knows(definition.Name)
                && (GetAbilities(definition) is not [TriggeredAbility pump]
                    || !AttackSelfPumpRecipe.Supports(definition, pump))
            || !manifestApplied && read.Unreadable.Any(line => AttackSelfPumpRecipe.IsCandidate(definition.Name, line));
        var unreadEntryToken = (EntryTokenLandRecipe.Knows(definition.Name) && !EntryTokenLandRecipe.Accept(this, definition))
            || FixedEntryTokenRecipe.Knows(definition.Name)
            && (GetAbilities(definition) is not [TriggeredAbility token]
                || !FixedEntryTokenRecipe.Supports(definition, token));
        var unreadCounterSource = definition.Name == "Black Market"
            && (!BlackMarketRecipe.Matches(definition) || GetAbilities(definition).Count != 2
                || GetAbilities(definition).Any(ability => ability is not TriggeredAbility trigger || !BlackMarketRecipe.IsTrigger(definition, trigger)));
        var unreadEntrySearch = (EntryLibrarySearchRecipe.Knows(definition.Name, definition.SetCode) || definition.Name is VileEntomberRecipe.Name or DisciplesOfGixRecipe.Name)
            && (GetAbilities(definition) is not [TriggeredAbility search]
                || !EntryLibrarySearchRecipe.Supports(definition, search))
            || definition.Name == SolemnSimulacrumRecipe.Name && !SolemnSimulacrumRecipe.Accept(this, definition);
        if (!GetAbilities(definition).OfType<TriggeredAbility>().Any() && !unreadEntryIf && !unreadDrawTrigger && !unreadEntryReturn && !unreadEntryLife && !unreadEntryGainLand && !unreadPlayerTargetLand && !unreadCombatLand && !unreadEntryObligationLand && !unreadEntryScryLand && !unreadEntryScry && !unreadCreatureAdjustment && !unreadTeamBoost && !unreadSimpleEntry && !unreadEntryOneDamage && !unreadAttackPump && !unreadEntryToken && !unreadEntrySearch && !unreadCounterSource)
        {
            _importedTriggeredCards.Remove(definition.Id);
            _incompleteImportedTriggerText.Remove(definition.Id);
            return;
        }

        _importedTriggeredCards.Add(definition.Id);
        // An instant or sorcery's effect sentences are read by the spell reader, not by the ability reader, so they always appear
        // unread here; with its spell program registered they are not missing text beside its triggers (Rebound, Storm, Cascade,
        // "When you cycle ~"), the same as for a spell without triggers.
        var spellBodyRead = HasSpell(definition.Id) && !MagicCardTypes.IsPermanent(definition.Types)
            && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery));
        if (unreadDrawTrigger || unreadEntryReturn || unreadEntryLife || unreadEntryGainLand || unreadPlayerTargetLand || unreadCombatLand || unreadEntryObligationLand || unreadEntryScryLand || unreadEntryScry || unreadCreatureAdjustment || unreadTeamBoost || unreadSimpleEntry || unreadEntryOneDamage || unreadAttackPump || unreadEntryToken || unreadEntrySearch || unreadCounterSource || !manifestApplied && !spellBodyRead && read.Unreadable.Count != 0)
            _incompleteImportedTriggerText.Add(definition.Id);
        else
            _incompleteImportedTriggerText.Remove(definition.Id);
    }

    // The admission gate has verified the complete triggered recipe and registered definition.
    // Replacing avoids leaving an interpreter fragment or a previously applied copy beside it.
    internal void ReplaceAdmittedTrigger(string definitionId, TriggeredAbility ability)
    {
        _abilities[definitionId] = [ability];
        _importedTriggeredCards.Add(definitionId);
        _incompleteImportedTriggerText.Remove(definitionId);
    }

    /// <summary>
    /// Rejects imported trigger fragments without complete text/placement support. This is a
    /// refusal boundary, not certification that every other card or effect is fully implemented.
    /// Explicit hand-authored component fixtures retain their existing low-level trigger APIs.
    /// </summary>
    public bool HasUnavailableImportedTriggers(CardDefinition definition) =>
        (_importedTriggeredCards.Contains(definition.Id)
            && (_incompleteImportedTriggerText.Contains(definition.Id)
                || GetAbilities(definition).OfType<TriggeredAbility>()
                    .Any(ability => !MagicRules.SupportsAutomaticTrigger(definition, ability))))
        // A per-match domain holds a copy of this ledger (CopyImportGapsTo); the shared pool still answers for a card it
        // registered after the match took its copy.
        || (_inherited?.HasUnavailableImportedTriggers(definition) ?? false);
}
