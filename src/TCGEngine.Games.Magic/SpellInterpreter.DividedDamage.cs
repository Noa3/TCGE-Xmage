// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    /// <summary>
    /// "~ deals 5 damage divided as you choose among any number of targets.", optionally followed by untargeted sentences
    /// (DividedDamageAmong): the division is announced with the targets (CR 601.2d).
    /// </summary>
    private static ICardAbility? WithDividedDamage(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || !IsPrintedProgram(own)
            || !IsPrintedRowOrMode(own) || !MagicPrintedManaCost.IsSupported(own)) return null;
        var text = own.OracleText.Trim().TrimEnd('$').Trim();
        var sentences = System.Text.RegularExpressions.Regex.Split(text, @"(?<=\.) (?=[A-Z])");
        if (DividedDamageAmong.Read(sentences[0], own.Name) is not { } divided) return null;
        var closing = new List<IEffect>();
        foreach (var sentence in sentences.Skip(1))
        {
            if (sentence.Contains("target", StringComparison.Ordinal) || sentence.Contains("those", StringComparison.Ordinal)
                || ExactTriggerBody.Read(char.ToLowerInvariant(sentence[0]) + sentence[1..], own.Name) is not { Count: > 0 } read
                || read.Any(effect => effect is OptionalTriggerEffect or ResolutionChoiceEffect or EntryScryEffect or TargetedBody)) return null;
            closing.AddRange(read);
        }
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()))],
            [divided.Spec], [divided.Effect, .. closing], own.OracleText);
    }

    private static bool TryReadDividedDamage(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        var prefix = definition.Name + " deals 2 damage divided as you choose among one or two ";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var tail = text[prefix.Length..].TrimEnd('$').Trim();
        if (tail is not ("targets." or "target creatures and/or players.")
            || definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { new DividedDamageTargetSpec() }, new IEffect[] { new DividedDamageEffect() }, definition.OracleText);
        return true;
    }
}
