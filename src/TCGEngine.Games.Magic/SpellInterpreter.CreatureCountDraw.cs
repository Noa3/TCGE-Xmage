// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?:You )?Draw (?:[A-Za-z]+|[0-9]+) cards? for each\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountDrawPrefix();

    [GeneratedRegex(@"\ADraw (?:[A-Za-z]+ )?cards? equal to (?:the )?(?:highest|greatest|lowest)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HighestManaValueDrawPrefix();

    [GeneratedRegex(@"\ADraw (?:[A-Za-z]+ )?cards? equal to (?:the )?(?:power|toughness)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetCharacteristicDrawPrefix();

    [GeneratedRegex(@"\ADraw (?:[A-Za-z]+ )?cards? equal to (?:the )?number of (?:instant|sorcery)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardSpellCountDrawPrefix();

    [GeneratedRegex(@"\A(?:Convoke\$)?Choose a creature type\.\s*Draw\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ChosenSubtypeDrawPrefix();

    [GeneratedRegex(@"\ADraw a card for each creature you control\.\$Ferocious (?:--|-|—|&mdash;) You gain 4 life for each creature you control with power 4 or greater\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShamanicRevelationText();

    private static bool TryReadCreatureCountDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!CountDrawPrefix().IsMatch(text) && !HighestManaValueDrawPrefix().IsMatch(text)
            && !TargetCharacteristicDrawPrefix().IsMatch(text) && !GraveyardSpellCountDrawPrefix().IsMatch(text)
            && !ChosenSubtypeDrawPrefix().IsMatch(text)) return false;
        // Own the complete count instruction: the generic draw prefix must not discard its qualifier.
        var arcaneSpiritDraw = definition.Types.SequenceEqual(new[] { MagicCardTypes.Sorcery, "Arcane" })
            && definition.PrintedManaCost == "{4}{U}"
            && string.Equals(text, "Draw a card for each Spirit you control.", StringComparison.OrdinalIgnoreCase);
        if ((definition.Types.Count != 1 && !arcaneSpiritDraw) || !MagicPrintedManaCost.IsSupported(definition)) return true;
        if (ChosenSubtypeDrawPrefix().IsMatch(text))
        {
            // Distant Melody ({3}{U}) and Harmonized Crescendo (Convoke, {4}{U}{U}) print the
            // same choose-then-draw instructions; the bounded reader owns both whole texts
            // (the numbered-program path presents the text without its Convoke line too).
            if ((definition.HasType(MagicCardTypes.Sorcery) || definition.HasType(MagicCardTypes.Instant))
                && ((definition.PrintedManaCost == "{3}{U}"
                        && string.Equals(text, "Choose a creature type. Draw a card for each permanent you control of that type.", StringComparison.OrdinalIgnoreCase))
                    || (definition.PrintedManaCost == "{4}{U}{U}"
                        && (string.Equals(text, "Choose a creature type. Draw a card for each permanent you control of that type.", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(text, "Convoke$Choose a creature type. Draw a card for each permanent you control of that type.", StringComparison.OrdinalIgnoreCase)))))
                ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
                    new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
                    Array.Empty<ITargetSpec>(), new IEffect[] { new ChooseCreatureTypeDrawEffect() }, definition.OracleText);
            return true;
        }
        IDynamicValue value;
        var discardAfterDraw = false;
        IDynamicValue? lifeAfterDraw = null;
        IDynamicValue? boostAfterDraw = null;
        ITargetSpec[] targets = [];
        if (string.Equals(text, "Draw a card for each attacking creature.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Instant) && definition.PrintedManaCost == "{2}{U}")
            value = new CountAttackingCreatures();
        else if (string.Equals(text, "Draw a card for each creature you control.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{4}{G}{G}")
            value = new CountCreaturesYouControl();
        else if (ShamanicRevelationText().IsMatch(text)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{3}{G}{G}")
        {
            value = new CountCreaturesYouControl();
            lifeAfterDraw = new ScaledValue(new CountControlledCreaturesWithPowerAtLeast(4), 4);
        }
        else if (string.Equals(text, "Draw a card for each creature you control with power 4 or greater. Then creatures you control get +X/+X until end of turn, where X is the number of cards in your hand.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{4}{G}{G}")
        {
            value = new CountControlledCreaturesWithPowerAtLeast(4);
            boostAfterDraw = new CountCardsInHand();
        }
        else if (string.Equals(text, "Draw cards equal to the power of target creature you control.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{4}{G}")
        {
            value = new TargetPower(0);
            targets = [new TargetSpec("target creature you control", (state, chooser, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == chooser
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))];
        }
        else if (string.Equals(text, "Draw a card for each creature card in your graveyard.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{5}{G}")
            value = new CountCreatureCardsInYourGraveyard();
        else if (string.Equals(text, "Draw cards equal to the number of instant and sorcery cards in your graveyard.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{4}{U}{U}")
            value = new CountInstantOrSorceryCardsInYourGraveyard();
        else if (string.Equals(text, "Draw a card for each Island you control.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{5}{U}")
            value = new CountIslandsYouControl();
        else if (string.Equals(text, "Draw a card for each tapped creature target opponent controls.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{2}{U}")
        {
            value = new CountTappedCreaturesControlledByTargetPlayer();
            targets = [new PlayerTargetSpec(true)];
        }
        else if (string.Equals(text, "Draw a card for each different power among creatures you control.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{1}{G}{U}")
            value = new CountDistinctCreaturePowersYouControl();
        else if (string.Equals(text, "Draw a card for each different mana value among nonland permanents you control.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{2}{U}")
            value = new CountDistinctNonlandPermanentManaValuesYouControl();
        else if ((string.Equals(text, "Draw cards equal to the highest converted mana cost among permanents you control.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Draw cards equal to the greatest mana value among permanents you control.", StringComparison.OrdinalIgnoreCase))
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{4}{U}")
            value = new GreatestControlledPermanentManaValue();
        else if ((string.Equals(text, "Draw cards equal to the highest converted mana cost among artifacts you control.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Draw cards equal to the highest mana value among artifacts you control.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Draw cards equal to the greatest mana value among artifacts you control.", StringComparison.OrdinalIgnoreCase))
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{3}{U}")
            value = new GreatestControlledPermanentManaValue(ControlledManaValueSubject.Artifacts);
        else if ((string.Equals(text, "Draw cards equal to the highest mana value among historic permanents you control.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Draw cards equal to the greatest mana value among historic permanents you control.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Draw cards equal to the greatest mana value among historic permanents you control. (Artifacts, legendaries, and Sagas are historic.)", StringComparison.OrdinalIgnoreCase))
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{2}{U}{U}")
            value = new GreatestControlledPermanentManaValue(ControlledManaValueSubject.HistoricPermanents);
        else if (string.Equals(text, "Draw a card for each Human you control.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{2}{U}")
            value = new CountSubtypePermanents("Human");
        else if (arcaneSpiritDraw)
            value = new CountSubtypePermanents("Spirit");
        else if (string.Equals(text, "Draw a card for each Bird on the battlefield.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{3}{U}")
            value = new CountSubtypePermanents("Bird", false);
        else if (string.Equals(text, "Draw a card for each Island you control, then discard two cards.", StringComparison.OrdinalIgnoreCase)
            && definition.HasType(MagicCardTypes.Instant) && definition.PrintedManaCost == "{4}{U}")
        {
            value = new CountIslandsYouControl();
            discardAfterDraw = true;
        }
        else return true;
        IEffect[] effects = boostAfterDraw is { } boost ? [new DrawCardsEffect(value), new ModifyControlledCreatureStatsByValueEffect(boost)]
            : lifeAfterDraw is { } life ? [new DrawCardsEffect(value), new ChangeLifeEffect(life)]
            : discardAfterDraw ? [new DrawCardsEffect(value), new DiscardEffect(2)] : [new DrawCardsEffect(value)];
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], targets,
            effects, definition.OracleText);
        return true;
    }
}
