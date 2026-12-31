// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Class enchantments (CR 716): "{cost}: Level N" activations put level counters on the Class; abilities
/// printed after a level-up line hold only while the Class has at least that many level counters, and
/// "When this Class becomes level N" triggers when a level counter takes it to N.
/// </summary>
internal static partial class ClassEnchantment
{
    internal sealed record Band(int Min, IReadOnlyList<string> Lines);
    internal sealed record Classes(IReadOnlyList<Band> Bands, IReadOnlySet<string> BandLines);

    [GeneratedRegex(@"\A(?<cost>(?:\{[^}]+\}(?:\s*\{[^}]+\})*)): Level (?<n>\d{1,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex LevelUpLine();

    internal static (string Cost, int Level)? LevelUpOf(string line) =>
        LevelUpLine().Match(line.Trim()) is { Success: true } match
            ? (Regex.Replace(match.Groups["cost"].Value, @"\s+", ""), int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture)) : null;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Classes?> Cache = new(StringComparer.Ordinal);

    internal static Classes? Of(string oracleText) => !oracleText.Contains(": Level ", StringComparison.Ordinal) ? null
        : Cache.GetOrAdd(oracleText, text =>
        {
            var fields = text.Split('$').Select(field => field.Trim()).ToArray();
            if (!fields.Any(field => LevelUpOf(field) is not null)) return null;
            var bands = new List<Band>();
            var bandLines = new HashSet<string>(StringComparer.Ordinal);
            List<string>? current = null;
            var min = 0;
            foreach (var field in fields)
            {
                if (LevelUpOf(field) is { } up)
                {
                    current = [];
                    bands.Add(new Band(up.Level, current));
                    min = up.Level;
                    bandLines.Add(field);
                    continue;
                }
                if (current is null) continue;
                _ = min;
                if (field.Length > 0) { current.Add(field); bandLines.Add(field); }
            }
            return bands.Count == 0 ? null : new Classes(bands, bandLines);
        });

    [GeneratedRegex(@"\AWhen this Class becomes level (?<n>\d{1,2}), ", RegexOptions.CultureInvariant)]
    private static partial Regex BecomesHead();

    internal static bool IsBecomesLine(string line) => BecomesHead().IsMatch(line.Trim());

    internal static TriggeredAbility? ReadBecomes(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        if (BecomesHead().Match(text) is not { Success: true } head) return null;
        var level = int.Parse(head.Groups["n"].Value, CultureInfo.InvariantCulture);
        var rest = text[head.Length..];
        if (body(rest) is not { } effects) return null;
        return TargetedTriggerBody.Expand(new TriggeredAbility(id, "When this Class becomes level " + level,
            TriggerType.OnCountersPut, [], [], effects, text, [new LevelBecomesCondition(level)],
            needsOnBattlefield: true, step: ""));
    }

    /// <summary>
    /// The level counters a Class line needs to hold (CR 716.2: level = counters + 1, so "Level N"
    /// needs N-1 counters): the band the line is printed in, or 0 for a line outside every band.
    /// </summary>
    internal static int RequiredCounters(CardDefinition definition, string line)
    {
        var classes = Of(definition.OracleText);
        if (classes is null) return 0;
        var trimmed = line.Trim();
        return classes.Bands.Where(band => band.Lines.Contains(trimmed))
            .Select(band => band.Min - 1).DefaultIfEmpty(0).Min();
    }

    /// <summary>
    /// A band trigger ("Whenever you attack, ..." printed after a Level N line) carries its band as a
    /// leading LevelBandCondition: supported exactly when the same trigger without that condition is.
    /// Collection evaluates the band condition itself (TriggerEngine.Satisfied), so nothing here
    /// re-checks the counters.
    /// </summary>
    internal static bool SupportsBandTrigger(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability.Conditions.Count == 0 || ability.Conditions[0] is not LevelBandCondition band) return false;
        var rest = ability.Conditions.Skip(1).ToArray();
        if (Of(definition.OracleText)?.Bands.Any(b => b.Min - 1 == band.Min && b.Lines.Contains(ability.Text.Trim())) != true)
            return false;
        var stripped = new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs,
            ability.Targets, ability.Effects, ability.Text, rest, ability.NeedsOnBattlefield, ability.Step);
        return MagicRules.SupportsAutomaticTrigger(definition, stripped);
    }

    internal static bool SupportsBecomes(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCountersPut, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [LevelBecomesCondition condition] }
        && BecomesHead().Match(ability.Text) is { Success: true } head
        && int.Parse(head.Groups["n"].Value, CultureInfo.InvariantCulture) == condition.Level
        && (ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
            && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            || ability.Targets.Count > 0 && TargetedTriggerBody.Supports(definition, ability));
}

/// <summary>
/// "When this Class becomes level N": a Class is level 1 + its level counters (CR 716.2), so becoming
/// level N is crossing to N-1 counters.
/// </summary>
internal sealed record LevelBecomesCondition(int Level) : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"this Class becomes level {Level}";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects is [var card] && card == context.Resolution.Source
        && context.State.Cards.TryGet(card) is { } source && source.CounterTotal(LevelUp.Counter) >= Level - 1;
}
