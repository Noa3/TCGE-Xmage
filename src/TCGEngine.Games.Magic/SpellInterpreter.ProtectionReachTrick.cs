// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget creature(?: you control)? gets [+-]?\d+/[+-]?\d+ and gains (?:hexproof|reach)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ProtectionReachTrickPrefix();

    [GeneratedRegex(@"\ATarget creature(?<own> you control)? gets (?<power>\+\d+)/(?<toughness>\+\d+) and gains (?<keyword>hexproof|reach) until end of turn\."
        + @"(?:(?<reachReminder> \(It can block creatures with flying\.\))|(?<hexproofReminder> \(It can't be the target of spells or abilities (?:your|you) opponents control\.\)))?"
        + @"(?:(?:\s+|\s*\${1,2}\s*)(?:(?<untap>Untap it\.)|(?<counter>Put a \+1/\+1 counter on it\.)))?\z", RegexOptions.IgnoreCase)]
    private static partial Regex ProtectionReachTrickText();

    private static bool TryReadProtectionReachTrick(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if ((!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery))
            || !ProtectionReachTrickPrefix().IsMatch(text)) return false;

        // Own the complete program before legacy parsing: an unknown tail must not lose its effect.
        // Lesson is a passive spell subtype here, not an Adventure or alternative-cast instruction.
        if (definition.Types.Count != 1 && !definition.Types.SequenceEqual(new[] { MagicCardTypes.Instant, "Lesson" })) return true;
        var match = ProtectionReachTrickText().Match(text);
        if (!match.Success || !int.TryParse(match.Groups["power"].Value, out var power)
            || !int.TryParse(match.Groups["toughness"].Value, out var toughness)) return true;
        var keyword = match.Groups["keyword"].Value.ToLowerInvariant();
        var own = match.Groups["own"].Success;
        if ((keyword == MagicKeywords.Hexproof && (!own || match.Groups["reachReminder"].Success))
            || (keyword == MagicKeywords.Reach && (own || match.Groups["hexproofReminder"].Success))) return true;

        var effects = new List<IEffect>
        {
            new ModifyStatsEffect(power, toughness, "until end of turn"),
            new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, keyword),
        };
        if (match.Groups["untap"].Success) effects.Add(new UntapTargetEffect());
        if (match.Groups["counter"].Success) effects.Add(new AddCounterEffect(MagicCounters.PlusOnePlusOne));
        var target = own
            ? new TargetSpec("target creature you control", (state, chooser, id) =>
                state.Cards.TryGet(id) is { } card && card.Controller == chooser
                && MagicTargets.Creature.IsLegalTarget(state, id, chooser))
            : TargetFor("creature");
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, effects, definition.OracleText);
        return true;
    }
}
