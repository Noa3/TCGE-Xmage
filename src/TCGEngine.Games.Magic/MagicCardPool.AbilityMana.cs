// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCardPool
{
    internal ICardAbility? FindRegisteredStackAbility(string id, string text)
    {
        if (RoyalDesignations.Find(id, text) is { } rule) return rule;
        if (SpeedRules.PrecombatRule.Id == id && SpeedRules.PrecombatRule.Text == text) return SpeedRules.PrecombatRule;
        // CR 603.7, 511.2: an "at end of combat" delayed ability, rebuilt from its id (EndOfCombatDelayed).
        if (EndOfCombatDelayed.Find(this, id, text) is { } endOfCombat) return endOfCombat;
        if (ElementalBlastRecipe.FindMode(this, id, text) is { } blast) return blast;
        if (FindModalStackAbility(id, text) is { } modal) return modal;
        // "When you do, ...": derived from its registered outer ability (ReflexiveTriggerEffect).
        if (ReflexiveTriggerEffect.IsReflexive(id) && id.IndexOf(':') is > 0 and var reflexiveCut && Find(id[..reflexiveCut]) is { } reflexiveSource
            && ReflexiveTriggerEffect.Find([.. GetAbilities(reflexiveSource), .. GetActivatedAbilities(reflexiveSource)], id, text) is { } reflexive)
            return reflexive;
        if (FindAdventureStackAbility(id, text) is { } adventure) return adventure;
        if (OracleInterpreter.ParseModalTriggerMode(id, text) is var (baseId, _, modeIndex) && baseId.IndexOf(':') is > 0 and var cut
            && Find(baseId[..cut]) is { } modalSource
            && GetAbilities(modalSource).OfType<TriggeredAbility>().FirstOrDefault(ability => ability.Id == baseId) is { } modalTrigger
            && OracleInterpreter.IsModalTrigger(modalTrigger)
            && modeIndex < ((ModalTriggerModesEffect)modalTrigger.Effects[0]).Modes.Count
            && OracleInterpreter.ModalTriggerModeAbility(modalTrigger, modeIndex) is { } modeAbility && modeAbility.Text == text)
            return modeAbility;
        // A face's id is its card's id and ":face:" (MagicSplitSpellAbility), so only that card's programs can match.
        if (id.LastIndexOf(":face:", StringComparison.Ordinal) is > 0 and var faceCut
            && _splitSpells.TryGetValue(id[..faceCut], out var faces)
            && faces.FirstOrDefault(program => program.Id == id && program.Text == text) is { } face
            && GetSplitSpellPrograms(face.Definition.Id) is not null) return face;
        if (id.EndsWith(":face:0+1", StringComparison.Ordinal)
            && Find(id[..^":face:0+1".Length]) is { } fusedSource
            && FusedSplitProgram(fusedSource) is { } fused && fused.Text == text) return fused;

        if (id.EndsWith(NextUpkeepCantripRecipe.TriggerSuffix, StringComparison.Ordinal)
            && Find(id[..^NextUpkeepCantripRecipe.TriggerSuffix.Length]) is { } delayedSource
            && NextUpkeepCantripRecipe.IsDelayedDrawSource(delayedSource) && text == NextUpkeepCantripRecipe.DrawText
            && ImportedTextCoverage.Accept(this, delayedSource, 0))
            return NextUpkeepCantripRecipe.Trigger(delayedSource);
        if (id == BerserkRecipe.TriggerId && text == BerserkRecipe.TriggerText
            && Find(BerserkRecipe.Printing) is { } berserk && BerserkRecipe.Accept(this, berserk))
            return BerserkRecipe.Trigger();
        if (id == TawnosEnduresRecipe.TriggerId && text == TawnosEnduresRecipe.TriggerText
            && Find(TawnosEnduresRecipe.Printing) is { } tawnos && TawnosEnduresRecipe.Accept(this, tawnos))
            return TawnosEnduresRecipe.Upkeep();
        if (id.EndsWith(OtherworldlyJourneyRecipe.TriggerSuffix, StringComparison.Ordinal)
            && Find(id[..^OtherworldlyJourneyRecipe.TriggerSuffix.Length]) is { } journey
            && OtherworldlyJourneyRecipe.IsReturnSource(journey) && ImportedTextCoverage.Accept(this, journey, 0)
            && OtherworldlyJourneyRecipe.Trigger(journey.Id) is { } returning && returning.Text == text)
            return returning;

        if (id.EndsWith(BasiliskCombatRecipe.EndSuffix, StringComparison.Ordinal)
            && Find(id[..^BasiliskCombatRecipe.EndSuffix.Length]) is { } basiliskSource
            && BasiliskCombatRecipe.IsCandidate(basiliskSource.Name, basiliskSource.SetCode)
            && ImportedTextCoverage.Accept(this, basiliskSource, 0)
            && BasiliskCombatRecipe.EndTrigger(basiliskSource) is { } basilisk && basilisk.Text == text)
            return basilisk;

        // Imported Oracle fragments can share a spell's ID/text but not its complete cast program.
        // Restore the same authoritative spell entry that AsSpellAbility selects during casting.
        if (id.EndsWith(":spell", StringComparison.Ordinal) && SpellEntry(id[..^6]) is { } spell
            && spell.Id == id && string.Equals(spell.Text, text, StringComparison.Ordinal)) return spell;

        ICardAbility? result = null;
        // A sacrificed token can cease to exist while its independent ability is still on the stack.
        foreach (var ability in _definitions.Values.Concat(_runtimeTokenDefinitions.Values)
            .SelectMany(d => d.Abilities).Concat(_abilities.Values.SelectMany(a => a)))
        {
            if (ability is not (ActivatedAbility or TriggeredAbility)
                || !string.Equals(ability.Id, id, StringComparison.Ordinal)
                || !string.Equals(ability.Text, text, StringComparison.Ordinal)) continue;
            if (result is not null && !ReferenceEquals(result, ability)) return null;
            result = ability;
        }
        // Rebuild only from the current registered implementation, never serialized effects.
        return result;
    }

    public static MagicMana.ManaCost AbilityManaCost(ActivatedAbility ability) => AbilityManaCost(ability, null);

    internal static MagicMana.ManaCost AbilityManaCost(ActivatedAbility ability, IReadOnlyList<string>? modes)
    {
        var generic = 0;
        var snow = 0;
        var colors = new List<MagicColors>();
        foreach (var cost in ability.Costs)
        {
            switch (cost)
            {
                case ResourceCost resource:
                    if (resource.Amount < 0) throw new ArgumentException("Negative ability mana cost.");
                    generic = checked(generic + resource.Amount);
                    break;
                case MagicManaCost mana:
                    if (mana.Cost.Value < 0 || mana.Cost.Colors is null)
                        throw new ArgumentException("Invalid colored ability mana cost.");
                    generic = checked(generic + mana.Cost.Value);
                    snow = checked(snow + mana.Cost.Snow);
                    colors.AddRange(mana.Cost.Colors);
                    break;
                case HybridFilterCost hybrid:
                    if (!hybrid.TrySelect(modes, out var input, out _))
                        throw new ArgumentException("Select exactly one printed hybrid payment and one printed output bundle.");
                    colors.Add(input);
                    break;
                // CR 107.3: the announced X of an activation cost (XCostActivation); unannounced questions read X as 0.
                case XManaCost x:
                    var announced = 0;
                    if (modes is not null && !XCostActivation.TryRead(modes, out announced))
                        throw new ArgumentException("Choose a value for X.");
                    generic = checked(generic + announced * x.Symbols);
                    break;
                case HybridManaCost printedHybrid:
                    var hybridChoice = HybridMana.ChoiceOf(modes);
                    if (modes is not null && hybridChoice is null)
                        throw new ArgumentException("Choose how to pay each hybrid mana symbol.");
                    if (HybridMana.Cost(printedHybrid.Printed, hybridChoice) is not { } paid)
                        throw new ArgumentException("The chosen hybrid payment does not fit the printed symbols.");
                    generic = checked(generic + paid.Value);
                    colors.AddRange(paid.Colors);
                    break;
                case HybridActivationCost hybrid:
                    if (!hybrid.TrySelect(modes, out var selected))
                        throw new ArgumentException("Select exactly one printed hybrid payment color.");
                    colors.Add(selected);
                    break;
            }
        }
        var result = new MagicMana.ManaCost(generic, colors, snow);
        _ = result.TotalRequired;
        return result;
    }
}

/// <summary>One colored mana for one hybrid symbol; unlike a filter cost, this has no output mode.</summary>
internal sealed record HybridActivationCost(MagicColors First, MagicColors Second) : ICost
{
    public string ResourceType => MagicResources.Mana;
    public int Amount => 1;
    public string Describe() => $"{{{First.Letter()}/{Second.Letter()}}}";

    internal IEnumerable<ActivateAbilityAction> Expand(ActivateAbilityAction action)
    {
        yield return action with { ChosenModes = [HybridFilterCost.Symbol(First)] };
        yield return action with { ChosenModes = [HybridFilterCost.Symbol(Second)] };
    }

    internal bool TrySelect(IReadOnlyList<string>? modes, out MagicColors color)
    {
        color = default;
        if (modes is not [var choice]) return false;
        if (choice == HybridFilterCost.Symbol(First)) color = First;
        else if (choice == HybridFilterCost.Symbol(Second)) color = Second;
        else return false;
        return true;
    }
}

/// <summary>
/// The mana part of an activation cost with hybrid symbols ("{1}{W/B}", "{G/U}{G/U}", CR 107.4e): the activation announces one half
/// per symbol in its choices (<c>magic.hybrid:&lt;letters&gt;</c>, HybridMana), which fixes the cost that is paid.
/// </summary>
internal sealed record HybridManaCost(string Printed) : ICost
{
    public string ResourceType => MagicResources.Mana;
    public int Amount => HybridMana.Cost(Printed, null)?.TotalRequired ?? 0;
    public string Describe() => Printed;

    /// <summary>One offer per distinct way to pay the hybrid symbols (none added when the ability has no hybrid cost).</summary>
    internal static IEnumerable<ActivateAbilityAction> Expand(ActivatedAbility ability, ActivateAbilityAction action)
    {
        if (ability.Costs.OfType<HybridManaCost>().FirstOrDefault() is not { } hybrid)
        {
            yield return action;
            yield break;
        }
        foreach (var choice in HybridMana.Choices(hybrid.Printed))
            yield return action with { ChosenModes = [.. action.ChosenModes, HybridMana.Prefix + choice] };
    }
}
