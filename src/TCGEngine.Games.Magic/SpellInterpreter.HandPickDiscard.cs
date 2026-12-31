// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget (?<who>opponent|player) reveals their hand\. You choose (?<what>a card|an? [A-Za-z ,]+? card) from it\. That player discards that card\.(?: You lose (?<life>[1-9]) life\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandPickDiscardSentence();

    // The same instruction as one step of the sentence walk (after "Draw a card.", in an activated or triggered body).
    // Only as the program's last instruction: the choice waits on resolution (HandPickChoiceEffect, ResolutionChoice.Trailing).
    [GeneratedRegex(@"\ATarget (?<who>opponent|player) reveals (?:their|his or her) hand\. You choose (?<what>a card|an? [A-Za-z ,]+? card) from it\. That player discards that card\.\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandPickDiscardStep();

    [GeneratedRegex(@"\ATarget (?<who>opponent|player) reveals their hand\. You choose (?<what>a card|an? [A-Za-z ,]+? card) from it(?:\. Exile| and exile) that card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandPickExileSentence();

    [GeneratedRegex(@"\ATarget (?<who>opponent|player) reveals their hand\. You choose (?<what>a card|an? [A-Za-z ,]+? card) from it\. That player discards that card\.(?<tail>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandPickDiscardWithTail();

    [GeneratedRegex(@"\ATarget (?<who>opponent|player) reveals their hand\. You choose (?<what>a card|an? [A-Za-z ,]+? card) from it\. That player shuffles that card into their library\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandPickShuffleLibrarySentence();

    [GeneratedRegex(@"\ATarget (?<who>opponent|player) reveals their hand\. You choose (?<what>a card|an? [A-Za-z ,]+? card) from it\. That player puts that card into their library third from the top\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandPickLibraryThirdSentence();

    [GeneratedRegex(@"\ATarget (?<who>opponent|player) reveals their hand\. You choose (?<what>a card|an? [A-Za-z ,]+? card)(?: from it)? with (?:converted mana cost|mana value) (?<mv>[34]) or greater and exile that card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandPickExileAtLeastSentence();

    internal static HandPickFilter? HandPickFilterOf(string phrase) => phrase switch
    {
        "a card" => HandPickFilter.Any,
        "a nonland card" => HandPickFilter.Nonland,
        "a noncreature, nonland card" => HandPickFilter.NoncreatureNonland,
        "a creature or planeswalker card" => HandPickFilter.CreatureOrPlaneswalker,
        "a creature card" => HandPickFilter.Creature,
        "an artifact card" => HandPickFilter.Artifact,
        "an artifact or creature card" => HandPickFilter.ArtifactOrCreature,
        "an instant or sorcery card" => HandPickFilter.InstantOrSorcery,
        "a noncreature card" => HandPickFilter.Noncreature,
        "an enchantment card" => HandPickFilter.Enchantment,
        "a nonland permanent card" => HandPickFilter.NonlandPermanent,
        "a creature, enchantment, or planeswalker card" => HandPickFilter.CreatureEnchantmentOrPlaneswalker,
        "a nonbasic land card" => HandPickFilter.NonbasicLand,
        "a nonlegendary, nonland card" => HandPickFilter.NonlegendaryNonland,
        "an artifact, instant, or sorcery card" => HandPickFilter.ArtifactInstantOrSorcery,
        "a green or white creature card" => HandPickFilter.GreenOrWhiteCreature,
        "a Spirit or Arcane card" => HandPickFilter.SpiritOrArcane,
        "a spirit or arcane card" => HandPickFilter.SpiritOrArcane,
        "a card with mana value 3 or greater" => HandPickFilter.ManaValueAtLeastThree,
        "a card with mana value 4 or greater" => HandPickFilter.ManaValueAtLeastFour,
        "a non land card" => HandPickFilter.Nonland,
        _ => null,
    };

    /// <summary>
    /// "Target opponent/player reveals their hand. You choose &lt;a kind of&gt; card from it. That player discards that card. [You lose
    /// N life.]" as a whole instant or sorcery (HandPickDiscardEffect; the choice is MagicRules.HandPickDiscard's).
    /// </summary>
    private static bool TryReadHandPickDiscard(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.TrimEnd('$').Trim();
        var discard = HandPickDiscardSentence().Match(text);
        var exile = discard.Success ? Match.Empty : HandPickExileSentence().Match(text);
        if (discard.Success || exile.Success)
        {
            var match = discard.Success ? discard : exile;
            if (HandPickFilterOf(match.Groups["what"].Value) is not { } filter) return false;
            if (!IsHandPickSpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return true;
            var opponents = match.Groups["who"].Value == "opponent";
            var life = discard.Success && match.Groups["life"].Success ? match.Groups["life"].Value[0] - '0' : 0;
            IEffect effect = discard.Success
                ? new HandPickDiscardEffect(filter, opponents, life)
                : new HandPickExileEffect(filter);
            ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
                new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
                new ITargetSpec[] { new PlayerTargetSpec(opponentsOnly: opponents) },
                new IEffect[] { effect }, definition.OracleText);
            return true;
        }
        // Batched instructions after the reveal-and-choose reveal (Brainbite, Harsh Scrutiny,
        // Thought Erasure, Toll of the Invasion, Gix's Caress) and alternate card destinations
        // (Perish the Thought, Lost Hours) read from the whole printed program.
        if (ProgramText(definition) is not { } program) return false;
        if (HandPickShuffleLibrarySentence().Match(program) is { Success: true } shuffle
            && HandPickFilterOf(shuffle.Groups["what"].Value) is { } shuffleFilter
            && TryHandPickChoiceAbility(definition, cost, shuffleFilter, shuffle.Groups["who"].Value == "opponent",
                HandPickChoiceMove.ShuffleIntoLibrary, out ability)) return true;
        if (HandPickLibraryThirdSentence().Match(program) is { Success: true } third
            && HandPickFilterOf(third.Groups["what"].Value) is { } thirdFilter
            && TryHandPickChoiceAbility(definition, cost, thirdFilter, third.Groups["who"].Value == "opponent",
                HandPickChoiceMove.LibraryThirdFromTop, out ability)) return true;
        if (HandPickExileAtLeastSentence().Match(program) is { Success: true } atLeast
            && atLeast.Groups["mv"].Value is ("3" or "4")
            && TryHandPickSpellAbility(definition, cost, atLeast.Groups["who"].Value == "opponent",
                [new HandPickExileEffect(atLeast.Groups["mv"].Value == "3"
                    ? HandPickFilter.ManaValueAtLeastThree : HandPickFilter.ManaValueAtLeastFour)], out ability)) return true;
        if (HandPickDiscardWithTail().Match(program) is { Success: true } withTail
            && HandPickFilterOf(withTail.Groups["what"].Value) is { } tailFilter
            && ReadHandPickTailEffects(definition, withTail.Groups["tail"].Value.Trim()) is { Count: > 0 } tailEffects
            && TryHandPickSpellAbility(definition, cost, withTail.Groups["who"].Value == "opponent",
                [new HandPickDiscardEffect(tailFilter, withTail.Groups["who"].Value == "opponent"), .. tailEffects], out ability))
            return true;
        return false;
    }

    private static bool IsHandPickSpellShape(CardDefinition definition) =>
        definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Arcane");

    private static bool TryHandPickChoiceAbility(CardDefinition definition, MagicMana.ManaCost? cost, HandPickFilter filter,
        bool opponentsOnly, HandPickChoiceMove move, out ICardAbility? ability)
    {
        ability = null;
        if (!IsHandPickSpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: opponentsOnly)],
            [new HandPickChoiceEffect(filter, opponentsOnly, move)], definition.OracleText);
        return true;
    }

    private static bool TryHandPickSpellAbility(CardDefinition definition, MagicMana.ManaCost? cost, bool opponentsOnly,
        IEffect[] effects, out ICardAbility? ability)
    {
        ability = null;
        if (!IsHandPickSpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
            [new PlayerTargetSpec(opponentsOnly: opponentsOnly)], effects, definition.OracleText);
        return true;
    }

    private static IReadOnlyList<IEffect>? ReadHandPickTailEffects(CardDefinition definition, string tail)
    {
        if (ExactTriggerBody.Read(AsClause(tail, definition.Name), definition.Name) is not { Count: > 0 } read) return null;
        var effects = new List<IEffect>(read.Count);
        foreach (var effect in read)
        {
            IEffect? converted = effect switch
            {
                EntryScryEffect { ForActivation: false } scry => new ScryChoiceEffect(scry.Count),
                SurveilEffect surveil => new SurveilChoiceEffect(surveil.Count),
                DrawCardsEffect { Who: null } draw => draw,
                CreateTokenEffect token => token,
                AmassEffect amass => amass,
                _ => null,
            };
            if (converted is null) return null;
            effects.Add(converted);
        }
        if (effects.Take(effects.Count - 1).Any(effect => effect is ResolutionChoiceEffect)) return null;
        return effects;
    }
}
