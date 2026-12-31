// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// CR 608.3: a resolving permanent spell puts the permanent onto the battlefield and does nothing else. When a permanent's
/// whole text is keywords plus triggered and activated abilities, the spell reader still found the instruction inside those
/// abilities ("When X enters, it deals 2 damage to each opponent", "{T}: X deals 1 damage to any target") and gave it to the
/// spell, so casting the permanent performed the ability once more, or demanded a target. Such a spell keeps its id, name,
/// cost and text and loses the borrowed effects and targets.
/// </summary>
internal static partial class PermanentSpellText
{
    [GeneratedRegex(@"\A[A-Za-z][A-Za-z ,;']*(?:\s*\([^()]*\))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeywordField();

    private static bool IsAbilityField(string field)
    {
        var text = field.Trim();
        if (text.StartsWith("When ", StringComparison.Ordinal) || text.StartsWith("Whenever ", StringComparison.Ordinal)
            || text.StartsWith("At the beginning ", StringComparison.Ordinal)) return true;
        var colon = text.IndexOf(": ", StringComparison.Ordinal);
        var quote = text.IndexOf('"');
        return colon > 0 && colon <= 80 && (quote < 0 || quote > colon) && text.StartsWith('{') && !text[..colon].Contains('(');
    }

    internal static ICardAbility? WithoutAbilityEffects(CardDefinition definition, ICardAbility? spell)
    {
        if (spell is not ActivatedAbility read || read.Effects.Count == 0 && read.Targets.Count == 0
            // CR 303.4a: an Aura spell's target and attachment come from its enchant keyword, not from an ability.
            || read.Effects is [AttachAuraEffect]
            || !MagicCardTypes.IsPermanent(definition.Types) || definition.HasType(MagicCardTypes.Land)) return spell;
        var fields = definition.OracleText.Split('$')
            .Select(field => Regex.Replace(field, @"<i>.*?</i>", string.Empty).Trim())
            .Where(field => field.Length > 0).ToArray();
        if (fields.Length == 0 || !fields.Any(IsAbilityField)
            || !fields.All(field => IsAbilityField(field) || !field.Contains('.') && KeywordField().IsMatch(field))) return spell;
        return new ActivatedAbility(read.Id, read.Name, read.Costs, [], [], read.Text);
    }
}
