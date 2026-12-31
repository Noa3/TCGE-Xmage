// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    // Whole text only: an unread second instruction must not become an empty successful cantrip.
    [GeneratedRegex(@"\ATarget creature gains (?<keyword>flying|haste|deathtouch|trample) until end of turn\."
        + @"(?<deathtouchReminder> \(Any amount of damage it deals to a creature is enough to destroy (?:that creature|it)\.\))?"
        + @"(?:(?:\s+|\s*\${1,2}\s*)(?<draw>Draw a card\.))?\z", RegexOptions.IgnoreCase)]
    private static partial Regex TargetedTemporaryKeywordText();

    [GeneratedRegex(@"\ATarget creature gains (?<keywords>deathtouch and indestructible|trample and haste) until end of turn\."
        + @"(?:(?:\s+|\s*\${1,2}\s*)(?<draw>Draw a card\.))?\z", RegexOptions.IgnoreCase)]
    private static partial Regex TargetedCompoundKeywordText();

    // Any list of keywords a turn-bound grant is honoured for (SourceSelfBody.IsGrantable), for plain instants and sorceries.
    [GeneratedRegex(@"\ATarget creature gains (?<keywords>[a-z ,]+?) until end of turn\."
        + @"(?:(?:\s+|\s*\${1,2}\s*)(?<draw>Draw a card\.))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TargetedKeywordListText();

    [GeneratedRegex(@"\ATarget creature gains (?:deathtouch and indestructible|trample and haste)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TargetedCompoundKeywordStart();

    [GeneratedRegex(@"\ATarget creature gets (?<power>[+-]\d+)/(?<toughness>[+-]\d+) until end of turn\."
        + @"(?:\s+|\s*\${1,2}\s*)(?<draw>Draw a card\.)\z", RegexOptions.IgnoreCase)]
    private static partial Regex TargetedStatCantripText();

    [GeneratedRegex(@"\ATarget creature gets [+-]\d+/[+-]\d+ until end of turn\."
        + @"(?:\s+|\s*\${1,2}\s*)Draw\b", RegexOptions.IgnoreCase)]
    private static partial Regex TargetedStatCantripStart();

    [GeneratedRegex(@"\A(?<operation>Tap|Untap) target creature\."
        + @"(?:\s+|\s*\${1,2}\s*)(?<draw>Draw a card\.)\z", RegexOptions.IgnoreCase)]
    private static partial Regex TargetedTapCantripText();

    [GeneratedRegex(@"\A(?:Tap|Untap) target creature\.(?:\s+|\s*\${1,2}\s*)Draw\b", RegexOptions.IgnoreCase)]
    private static partial Regex TargetedTapCantripStart();

    // True means this reader owns the text, including a null result for an unread owned variant.
    // Such a refusal must not fall through to the legacy sentence walk and silently lose its draw.
    private static bool TryReadTargetedTemporarySpell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        var compound = TargetedCompoundKeywordStart().IsMatch(text);
        var match = compound ? TargetedCompoundKeywordText().Match(text) : TargetedTemporaryKeywordText().Match(text);
        var effects = new List<IEffect>();
        if (compound)
        {
            // Own the entire pair program: unread costs, types, durations or tails cannot lose a clause.
            if (!match.Success || definition.Types.Count != 1) return true;
            var keywords = match.Groups["keywords"].Value.ToLowerInvariant().Split(" and ", StringSplitOptions.None);
            effects.Add(new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keywords));
        }
        else if (match.Success)
        {
            var keyword = match.Groups["keyword"].Value.ToLowerInvariant();
            // New keyword recipes require plain spell types; only Deathtouch owns its reminder.
            if ((keyword is MagicKeywords.Deathtouch or MagicKeywords.Trample && definition.Types.Count != 1)
                || (keyword != MagicKeywords.Deathtouch && match.Groups["deathtouchReminder"].Success)) return true;
            effects.Add(new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword));
        }
        else if (TargetedKeywordListText().Match(text) is { Success: true } list
                 && KeywordGrants.Parse(list.Groups["keywords"].Value) is { Count: > 0 } granted && granted.All(SourceSelfBody.IsGrantable))
        {
            if (definition.Types.Count != 1) return true;
            match = list;
            effects.Add(new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, [.. granted]));
        }
        else if (TargetedTapCantripStart().IsMatch(definition.OracleText.Trim()))
        {
            match = TargetedTapCantripText().Match(definition.OracleText.Trim());
            if (!match.Success) return true;
            effects.Add(match.Groups["operation"].Value.Equals("Untap", StringComparison.OrdinalIgnoreCase)
                ? new UntapTargetEffect() : new TapTargetEffect());
        }
        else
        {
            if (!TargetedStatCantripStart().IsMatch(definition.OracleText.Trim())) return false;
            match = TargetedStatCantripText().Match(definition.OracleText.Trim());
            if (!match.Success || !int.TryParse(match.Groups["power"].Value, out var power)
                || !int.TryParse(match.Groups["toughness"].Value, out var toughness)) return true;
            effects.Add(new ModifyStatsEffect(power, toughness, "until end of turn"));
        }
        if (match.Groups["draw"].Success) effects.Add(new DrawCardsEffect(1));
        ability = new ActivatedAbility(
            $"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { TargetFor("creature") },
            effects,
            definition.OracleText);
        return true;
    }
}
