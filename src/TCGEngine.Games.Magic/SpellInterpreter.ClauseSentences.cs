// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou may play (?<n>an|two) additional lands? this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AdditionalLandThisTurn();

    [GeneratedRegex(@"\A\s*(?:<i>)?\([^()]*\)(?:</i>)?", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingReminder();

    [GeneratedRegex(@"\b(?:it|its|that|they|them|their|those|target|this way|instead|If|if|unless|Otherwise|otherwise)\b", RegexOptions.CultureInvariant)]
    private static partial Regex BackReference();

    /// <summary>
    /// The walk's last resort for the sentence it stands at: an untargeted instruction the strict clause reader knows
    /// (ExactTriggerBody: "Create a Food token.", "Each opponent loses 2 life.", "Untap up to three lands.", "You may discard a
    /// card. If you do, draw a card."), "Learn.", a land-play permission this turn, or putting a land from hand. Returns the
    /// effects and the text after the sentence, or null.
    /// </summary>
    /// <remarks>
    /// Instructions about the permanent carrying the text, about an event, or paid as an option are refused: a spell has
    /// no such permanent or event. A question asked on resolution must be the program's last instruction
    /// (<see cref="ResolutionChoice.Trailing"/>); the caller checks that once the program is complete.
    /// </remarks>
    private static (IReadOnlyList<IEffect> Effects, string Remaining)? ReadClauseSentence(CardDefinition definition, string rest)
    {
        // Spells only: ReadBody's other callers (trigger and activation bodies in OracleInterpreter) rely on a null for a
        // sentence the spell steps do not know, so their own readers (with the trigger's conditions) take it.
        if (!(definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))) return null;
        // Like the composed whole-program readers: only a printed row (or a printed program's part) is completed this way.
        if (!IsPrintedProgram(definition) || !IsPrintedRowOrMode(definition)) return null;
        var end = SentenceEnd(rest);
        var sentence = (end < 0 ? rest : rest[..end]).Trim();
        var after = end < 0 ? string.Empty : rest[end..];
        // A reminder right after the sentence explains it ("Learn. (You may reveal a Lesson card ...)").
        if (LeadingReminder().Match(after) is { Success: true } reminder) after = after[reminder.Length..];
        after = after.Trim().TrimStart('$').Trim();
        if (sentence.Length < 2 || !sentence.EndsWith('.')) return null;

        // Learn (CR 701.48a): reveal a Lesson card you own from outside the game, or discard a card to draw a card, or do
        // nothing. This engine has no cards outside the game, so the choice is the optional rummage.
        if (sentence == "Learn.")
            return ([new MayDiscardThenEffect([new DrawCardsEffect(1)])], after);
        // A delayed draw (DelayedDrawEffect; NextUpkeepCantripRecipe registers its trigger for any spell printing it).
        if (sentence == NextUpkeepCantripRecipe.DrawText)
            return ([new DelayedDrawEffect()], after);
        // Gorilla War Cry's global two-or-more-blockers stamp.
        if (sentence == "Creatures can't be blocked this turn except by two or more creatures.")
            return ([new MinTwoBlockersThisTurnEffect()], after);
        if (AdditionalLandThisTurn().Match(sentence) is { Success: true } land)
            return ([new TurnLandPlayInstruction(land.Groups["n"].Value == "two" ? 2 : 1, sentence)], after);
        if (sentence is "You may put a land card from your hand onto the battlefield."
            or "You may put a land card from your hand onto the battlefield tapped.")
            return ([new PutLandFromHandChoiceEffect(sentence.EndsWith(" tapped.", StringComparison.Ordinal))], after);
        // "Each instant and sorcery card in your graveyard gains flashback until end of turn. The
        // flashback cost is equal to its mana cost." (Past in Flames): the cost sentence is part of
        // the grant, not a second instruction.
        if (sentence == "Each instant and sorcery card in your graveyard gains flashback until end of turn.")
        {
            const string costSentence = "The flashback cost is equal to its mana cost.";
            var remaining = after.StartsWith(costSentence, StringComparison.Ordinal) ? after[costSentence.Length..].Trim().TrimStart('$').Trim() : after;
            return ([new GrantFlashbackAllEffect()], remaining);
        }

        // "You may <x>. If you do, <y>." is one instruction for the clause reader.
        var text = sentence;
        var pair = false;
        if (sentence.StartsWith("You may ", StringComparison.Ordinal) && after.StartsWith("If you do, ", StringComparison.Ordinal))
        {
            var second = SentenceEnd(after);
            if (second < 0) return null;
            text = sentence + " " + after[..second].Trim();
            after = after[second..].Trim().TrimStart('$').Trim();
            pair = true;
        }
        else if (BackReference().IsMatch(sentence) || sentence.Contains(" may ", StringComparison.Ordinal)
                 || sentence.StartsWith("You may ", StringComparison.Ordinal))
            return null;
        if (ExactTriggerBody.Read(AsClause(text, definition.Name), definition.Name) is not { Count: > 0 } read) return null;
        if (pair && read is not [MayDiscardThenEffect]) return null;
        var effects = new List<IEffect>();
        foreach (var effect in read)
        {
            if (effect is OptionalTriggerEffect or OptionalPaymentEffect or IEventPlayerEffect or GainEventAmountLifeEffect
                    or DrawEventAmountEffect or SourceEventAmountCountersEffect or ProliferateEffect
                    // Instructions about the permanent that carries the text have no spell meaning.
                    or PlusOneCounterOnSourceEffect or SacrificeSourceEffect or ReturnSourceToHandEffect or UntapSourceEffect
                    or NamedCounterOnSourceEffect or GrantSourceKeywordEffect or SourceToLibraryTopEffect or CountedSelfPumpEffect
                    or SwitchSourcePowerToughnessEffect or RemoveSourceFromCombatEffect
                || effect is ResolutionChoiceEffect and not (UntapUpToLandsEffect or MayDiscardThenEffect or PopulateEffect or AmassEffect
                    or ScryChoiceEffect or PutLandFromHandChoiceEffect or BolsterEffect)
                // A land put from hand by a spell is a resolution choice (PutLandFromHandChoiceEffect), not the ability one.
                || effect is OptionalLandFromHandEffect)
                return null;
            if (effect is EntryScryEffect scry)
            {
                if (scry.ForActivation) return null;
                effects.Add(new ScryChoiceEffect(scry.Count));
            }
            // Surveil asks on resolution like scry; as a spell instruction it is the resolution choice (SurveilChoiceEffect).
            else if (effect is SurveilEffect surveil) effects.Add(new SurveilChoiceEffect(surveil.Count));
            else effects.Add(effect);
        }
        return (effects, after);
    }

    /// <summary>A clause-sentence question (or a land put from hand) waits only as the program's last instruction.</summary>
    private static bool AsksOnlyLast(IReadOnlyList<IEffect> effects, IReadOnlyCollection<IEffect> fromClauses) =>
        effects.Take(effects.Count - 1).All(effect => !fromClauses.Contains(effect)
            || !ExactTriggerBody.IsQuestion(effect) && effect is not OptionalLandFromHandEffect)
        && (effects.Count == 0 || !fromClauses.Contains(effects[^1]) || effects[^1] is not ResolutionChoiceEffect
            // A discard before it asks its own question and resumes the program without the spell waiting on the stack
            // (measured on Frantic Search: the untap question outlived the spell).
            || ResolutionChoice.Trailing(effects) is not null && !effects.Take(effects.Count - 1).Any(effect => effect is DiscardEffect));
}
