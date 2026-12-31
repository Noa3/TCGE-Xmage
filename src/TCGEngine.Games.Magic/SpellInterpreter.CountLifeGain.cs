// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?:You )?Gain (?:[A-Za-z]+|[0-9]+) life for each\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountLifeGainPrefix();

    [GeneratedRegex(@"\b(?:You )?Gain (?:[A-Za-z]+|[0-9]+) life for each\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnimplementedCountLifeClause();

    private static bool TryReadCountLifeGain(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!CountLifeGainPrefix().IsMatch(text)) return false;
        // Unknown count subjects and compound tails must never become the first fixed life coefficient.
        var arcane = definition.Types.Count == 2 && definition.HasType(MagicCardTypes.Sorcery) && definition.HasType("Arcane");
        if ((definition.Types.Count != 1 && !arcane) || !definition.HasType(MagicCardTypes.Sorcery) || !MagicPrintedManaCost.IsSupported(definition)) return true;
        IDynamicValue? value = (text.ToLowerInvariant(), definition.PrintedManaCost, arcane) switch {
            ("you gain 2 life for each creature you control.", "{W}", false) => new ScaledValue(new CountCreaturesYouControl(), 2),
            ("you gain 1 life for each land you control.", "{4}{G}", false) => new CountBattlefieldLands(),
            ("you gain 1 life for each land you control.", "{3}{G}", true) => new CountBattlefieldLands(),
            ("you gain 1 life for each tapped artifact, creature, and land you control.", "{1}{G}", false) => new CountTappedArtifactCreatureOrLandPermanents(),
            ("you gain 2 life for each mountain target opponent controls.", "{1}{W}", false) => new ScaledValue(new CountBasicLandTypeControlledByTargetPlayer(MagicBasicLands.Mountain), 2),
            ("you gain 3 life for each black creature target opponent controls.", "{1}{W}", false) => new ScaledValue(new CountBlackCreaturesControlledByTargetPlayer(), 3),
            ("you gain 2 life for each card in your hand.", "{2}{W}{W}", false) => new ScaledValue(new CountCardsInHand(), 2),
            ("you gain 1 life for each forest on the battlefield.", "{G}", false) => new CountBattlefieldLands(MagicBasicLands.Forest, controlledOnly: false),
            ("you gain 2 life for each plains you control.", "{3}{W}{W}", false) => new ScaledValue(new CountBattlefieldLands(MagicBasicLands.Plains), 2),
            _ => null,
        };
        if (value is not null)
            ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
                new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
                value is ScaledValue { Base: CountBasicLandTypeControlledByTargetPlayer or CountBlackCreaturesControlledByTargetPlayer } ? new ITargetSpec[] { new PlayerTargetSpec(true) } : Array.Empty<ITargetSpec>(),
                new IEffect[] { new ChangeLifeEffect(value) }, definition.OracleText);
        return true;
    }
}
