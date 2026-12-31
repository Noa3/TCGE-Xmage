// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Change the text of target spell or permanent by replacing all instances of one color word
/// with another." (Sleight of Mind) / "... one basic land type with another." (Magical Hack):
/// one resolution-choice effect in two phases (the Ponder pattern — constant prompt, phase
/// carried by an announced mode on the resolution): first the word to change, then its
/// replacement. The substitution then applies in a plain follow-up effect: a permanent
/// carries it as an instance text replacement every later definition read honours; a spell
/// on the stack is re-read with the substituted text and its program swapped in place,
/// targets kept.
/// </summary>
internal sealed class TextChangeWordEffect(string[] words, bool untilEndOfTurn = false) : ResolutionChoiceEffect
{
    private const string FromModePrefix = "textchange-from:";

    internal string[] Words { get; } = words;
    internal bool UntilEndOfTurn { get; } = untilEndOfTurn;

    public override string Id => "text-change:word:" + string.Join("|", Words) + (UntilEndOfTurn ? ":eot" : "");
    public override string Describe() =>
        "change the text of the target spell or permanent by replacing one word with another";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a word in the target's text to change:";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (FromOf(resolution) is { } from)
            return Words.Where(word => word != from)
                .Select(word => new DecisionOption($"to:{word}", word)).ToArray();
        return TextChange.TargetText(state, resolution) is { } text
            ? Words.Where(word => text.Contains(word, StringComparison.OrdinalIgnoreCase))
                .Select(word => new DecisionOption($"word:{word}", word)).ToArray()
            : [];
    }

    internal override void NoOptions(EffectContext context) =>
        context.Log("There is no such word in the target's text; nothing changes.");

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count > 0 && selected[0].StartsWith("word:", StringComparison.Ordinal)
            ? [new TextChangeAnnounceFromEffect(selected[0]["word:".Length..]), this]
            : selected.Count > 0 && selected[0].StartsWith("to:", StringComparison.Ordinal)
                ? [new TextChangeApplyEffect(selected[0]["to:".Length..], UntilEndOfTurn)]
                : [];

    internal static string? FromOf(AbilityResolution resolution) =>
        resolution.ChosenModes?.FirstOrDefault(mode => mode.StartsWith(FromModePrefix, StringComparison.Ordinal))?[FromModePrefix.Length..];
}

/// <summary>Records the word chosen in phase one on the resolution (the phase marker).</summary>
internal sealed class TextChangeAnnounceFromEffect(string from) : EffectComponent
{
    internal string From { get; } = from;
    public override string Id => $"text-change:announce-from:{From}";
    public override string Describe() => FormattableString.Invariant($"change every \"{From}\"");

    public override void Resolve(EffectContext context) =>
        context.Resolution.AnnounceChosenMode($"textchange-from:{From}");
}

/// <summary>Applies the chosen substitution to the targeted spell or permanent.</summary>
internal sealed class TextChangeApplyEffect(string to, bool untilEndOfTurn = false) : EffectComponent
{
    internal string To { get; } = to;
    internal bool UntilEndOfTurn { get; } = untilEndOfTurn;

    public override string Id => $"text-change:apply:>{To}" + (UntilEndOfTurn ? ":eot" : "");
    public override string Describe() => FormattableString.Invariant($"change the word to \"{To}\"");

    public override void Resolve(EffectContext context)
    {
        if (TextChangeWordEffect.FromOf(context.Resolution) is not { } from) return;
        TextChange.ApplyToTarget(context.State, context.Runtime, context.Resolution, from, To, UntilEndOfTurn);
    }
}

internal static class TextChange
{
    internal static string? TargetText(MatchState state, AbilityResolution resolution)
    {
        if (resolution.StackTargets is [var item]
            && state.Stack.FirstOrDefault(entry => entry.Id == item) is { } spell)
            return state.Cards.TryGet(MagicRules.SpellCardOf(spell)) is { } source
                ? state.Cards.GetDefinition(source.Id).OracleText : null;
        return resolution.Targets is [var permanent] && state.Cards.TryGet(permanent) is not null
            ? state.Cards.GetDefinition(permanent).OracleText : null;
    }

    internal static void ApplyToTarget(MatchState state, IEffectRuntime runtime, AbilityResolution resolution, string from, string to,
        bool untilEndOfTurn = false)
    {
        var substitution = untilEndOfTurn
            ? FormattableString.Invariant($"{from}>{to}@{state.TurnNumber}")
            : $"{from}>{to}";
        if (resolution.StackTargets is [var item]
            && state.Stack.FirstOrDefault(entry => entry.Id == item) is { Countered: false } spell)
        {
            ApplyToSpell(state, runtime, spell, substitution);
            return;
        }
        if (resolution.Targets is [var permanent] && state.Cards.TryGet(permanent) is { } card)
        {
            card.TextReplacements.Add(substitution);
            runtime.Log(FormattableString.Invariant(
                $"The text of {state.Cards.GetDefinition(permanent).Name} changes: every \"{from}\" becomes \"{to}\"{(untilEndOfTurn ? " until end of turn" : "")}."));
        }
    }

    private static void ApplyToSpell(MatchState state, IEffectRuntime runtime, StackEntry spell, string substitution)
    {
        if (MagicRules.SpellCardOf(spell) is not { IsValid: true } source
            || state.Cards.TryGet(source) is not { } sourceCard)
        {
            runtime.Log("That spell's text cannot be changed.");
            return;
        }
        var definition = state.Cards.GetDefinition(sourceCard.Id);
        var substituted = CardRegistry.WithReplacements(definition, [substitution]);
        if (SpellInterpreter.Read(substituted, new MagicMana.ManaCost(0, [])) is not ActivatedAbility program
            || program.Effects.Count == 0)
        {
            // The substituted text may belong to a bespoke reader the journey cannot re-derive
            // (Terror's manifest program): patch the existing program's target specs by
            // re-reading their printed subjects with the word changed.
            if (PatchProgramTargets(state, runtime, spell, substitution)) return;
            runtime.Log(FormattableString.Invariant($"The changed text has no legal meaning ('{substituted.OracleText}'); the spell is unchanged."));
            return;
        }
        SwapProgram(state, runtime, spell, program, substitution);
    }

    private static bool PatchProgramTargets(MatchState state, IEffectRuntime runtime, StackEntry spell, string substitution)
    {
        if (spell.Resolution.Ability is not ActivatedAbility original) return false;
        var patched = new List<ITargetSpec>();
        var changed = false;
        foreach (var spec in original.Targets)
        {
            var describe = spec.Describe();
            if (describe.StartsWith("target ", StringComparison.Ordinal) && describe.Contains(substitution.Split('>')[0], StringComparison.Ordinal)
                && PermanentSubject.Read(CardRegistry.SubstituteWords(describe["target ".Length..], [substitution])) is { } test)
            {
                patched.Add(new TargetSpec(CardRegistry.SubstituteWords(describe, [substitution]),
                    (s, chooser, id) => s.Cards.TryGet(id) is { } card && test(s, card, chooser)));
                changed = true;
            }
            else patched.Add(spec);
        }
        if (!changed) return false;
        var program = new ActivatedAbility(original.Id, original.Name, original.Costs, patched,
            original.Effects, original.Text, original.CanActivateOnSelf, original.Activation, original.IsManaAbility);
        SwapProgram(state, runtime, spell, program, substitution);
        return true;
    }

    private static void SwapProgram(MatchState state, IEffectRuntime runtime, StackEntry spell, ActivatedAbility program, string substitution)
    {
        var old = spell.Resolution;
        var resolution = new AbilityResolution(old.Id, program, old.Source, old.Controller,
            old.Targets, old.ChosenModes, old.StackTargets, old.PlayerTargets)
        {
            EventController = old.EventController,
            TriggerObject = old.TriggerObject,
        };
        var swapped = new StackEntry(spell.Id, spell.SourceCard, spell.Ability, spell.Description,
            spell.Controller, resolution, spell.Kind) { Countered = spell.Countered };
        var entries = state.Stack.Select(entry => entry.Id == spell.Id ? swapped : entry).ToArray();
        state.ReplaceStack(entries);
        runtime.Log(FormattableString.Invariant(
            $"The text of {spell.Description} changes: {substitution.Replace(">", " becomes ")}."));
    }
}
