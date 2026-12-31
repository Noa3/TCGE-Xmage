// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Backup N (CR 702.165): "When this creature enters, put N +1/+1 counters on target creature. If that's another creature, it
/// gains the following abilities until end of turn." Read when every ability printed below the Backup line is a keyword the
/// until-end-of-turn grant honours (Boon-Bringer Valkyrie: "Flying, first strike, lifelink"); the entry trigger travels the
/// generic single-target path.
/// </summary>
internal static partial class Backup
{
    [GeneratedRegex(@"\ABackup (?<n>[1-9])(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\s*(?:<i>)?\([^()]*\)(?:</i>)?", RegexOptions.CultureInvariant)]
    private static partial Regex Reminder();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (!card.Types.Contains(MagicCardTypes.Creature) || Line().Match(line.Trim()) is not { Success: true } match) return null;
        var fields = card.OracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0).ToArray();
        var at = Array.IndexOf(fields, line.Trim());
        if (at < 0) return null;
        var keywords = new List<string>();
        // Only the keyword lines printed directly below Backup are the granted abilities; the
        // creature's own following abilities (an attack trigger, a sacrifice activation) are not
        // grants, and a Backup with no granted abilities is just the counters.
        foreach (var field in fields.Skip(at + 1))
        {
            var cleaned = Reminder().Replace(field, string.Empty).Trim();
            if (cleaned.Length == 0) continue;
            var parsed = new List<string>();
            var allKeywords = true;
            foreach (var piece in cleaned.TrimEnd('.').Split([", ", " and "], StringSplitOptions.RemoveEmptyEntries))
            {
                if (OracleInterpreter.ReadKeywords.KeywordFor(piece.Trim()) is not { } keyword || !TargetedTriggerBody.IsGrantable(keyword))
                {
                    allKeywords = false;
                    break;
                }
                parsed.Add(keyword);
            }
            if (!allKeywords) break;
            keywords.AddRange(parsed);
        }
        var n = match.Groups["n"].Value[0] - '0';
        return new TriggeredAbility($"{card.Id}:event{index}", "Backup " + n, TriggerType.OnEnterBattlefield, [], [new EntryPermanentTargetSpec("creature")],
            [new AddCounterEffect(MagicCounters.PlusOnePlusOne, n), new BackupGrantEffect(keywords)], line.Trim(), []);
    }
}

/// <summary>Backup's second sentence: another target creature gains the backup creature's printed keywords until end of turn.</summary>
internal sealed class BackupGrantEffect(IReadOnlyList<string> keywords) : EffectComponent
{
    internal IReadOnlyList<string> Keywords { get; } = keywords;
    public override string Id => "backup-grant:" + string.Join(",", Keywords);
    public override string Describe() => "if that's another creature, it gains " + string.Join(", ", Keywords) + " until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (Keywords.Count == 0 || context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target || target.Id == context.Resolution.Source)
            return;
        new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, [.. Keywords]).Resolve(context);
    }
}
