// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An activated ability with {X} in its cost whose effect uses X as the announced number (\"{X}, {T}: ~ deals X damage to
/// any target.\"): X is announced while activating (CR 602.2b, 601.2b) as <c>x:N</c> in the activation's choices, paid as
/// generic mana (<see cref="XManaCost"/>), and the body is read once per announced value by the ordinary activation
/// reader. The ability is read only when X = 1, 2 and 3 give the same targets and instructions.
/// </summary>
internal static partial class XCostActivation
{
    internal const string Prefix = "x:";

    [GeneratedRegex(@"\{X\}", RegexOptions.CultureInvariant)]
    private static partial Regex XSymbol();

    [GeneratedRegex(@"(?<![{\w])X(?![}\w])", RegexOptions.CultureInvariant)]
    private static partial Regex XWord();

    [GeneratedRegex(@"\bX (?:is|was|can't|equal)\b|\bwhere X\b|\bhalf X\b|\btwice X\b|\bX times\b|\bX plus\b|\bX minus\b|\bX target\b|\bup to X\b|\{X\}", RegexOptions.CultureInvariant)]
    private static partial Regex NotTheNumber();

    internal static ActivatedAbility? Read(XmageCard card, string line, Func<XmageCard, string, ICardAbility?> reader)
    {
        var text = line.Trim();
        var colon = text.IndexOf(": ", StringComparison.Ordinal);
        if (colon <= 0) return null;
        var cost = text[..colon];
        var body = text[(colon + 2)..];
        // "X can't be 0." (Lair of the Hydra) restricts the announced X itself; it is not a
        // "where X is" definition, so it comes off before the not-the-number guard below.
        body = System.Text.RegularExpressions.Regex.Replace(body, @"\s*X can't be \d+\.\z", "");
        // "Spend only red mana on X." is a payment restriction (SpendOnlyX), not part of the instruction.
        body = SpendOnlyX.StripSentence(body);
        var symbols = XSymbol().Matches(cost).Count;
        if (symbols is < 1 or > 2 || !XWord().IsMatch(body) || NotTheNumber().IsMatch(body)) return null;
        var plain = XSymbol().Replace(cost, string.Empty).Trim().TrimStart(',').Trim();
        if (plain.Length == 0) plain = "{0}";
        var programs = new ConcurrentDictionary<int, ActivatedAbility?>();
        ActivatedAbility? ProgramFor(int x) => programs.GetOrAdd(x, value =>
            AnnouncedXSpell.TextsFor(body, value).Distinct().Select(numbered =>
            {
                try { return reader(card, plain + ": " + numbered) as ActivatedAbility; }
                catch (ArgumentException) { return null; }
            }).FirstOrDefault(ability => ability is { IsManaAbility: false, Effects.Count: > 0 }));
        var samples = new[] { 1, 2, 3 }.Select(ProgramFor).ToArray();
        if (samples.Any(sample => sample is null)) return null;
        var first = samples[0]!;
        if (!samples.All(sample => sample!.Targets.Select(t => t.Describe()).SequenceEqual(first.Targets.Select(t => t.Describe()))
                && sample.Effects.Select(e => e.GetType()).SequenceEqual(first.Effects.Select(e => e.GetType()))
                && !sample.Effects.Any(ExactTriggerBody.IsQuestion))) return null;
        var sample2 = samples[1]!;
        var costs = sample2.Costs.Where(c => c is not MagicManaCost { Cost.TotalRequired: 0 }).Append(new XManaCost(symbols)).ToArray();
        return new ActivatedAbility(sample2.Id, sample2.Name, costs, sample2.Targets,
            [new AnnouncedXActivationEffect(text, x => ProgramFor(x)?.Effects)], text, sample2.CanActivateOnSelf, sample2.Activation, false);
    }

    internal static bool TryRead(IReadOnlyList<string>? modes, out int x)
    {
        x = 0;
        if (modes?.FirstOrDefault(mode => mode.StartsWith(Prefix, StringComparison.Ordinal)) is not { } chosen) return false;
        return int.TryParse(chosen.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out x)
            && chosen == Prefix + x.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Every activation offer with an announced X the controller's mana can pay, one per X up to a bound.</summary>
    internal static IEnumerable<ActivateAbilityAction> Expand(MatchState state, ActivatedAbility ability, ActivateAbilityAction action)
    {
        if (ability.Costs.OfType<XManaCost>().FirstOrDefault() is not { } xCost)
        {
            yield return action;
            yield break;
        }
        var fixedCost = MagicCardPool.AbilityManaCost(ability, null).TotalRequired;
        var budget = (int)Math.Clamp((MagicMana.Total(state, action.Player) - fixedCost) / xCost.Symbols, 0, 15);
        for (var x = ability.Effects is [AnnouncedXActivationEffect { AllowsZero: true }] ? 0 : 1; x <= budget; x++)
            yield return action with { ChosenModes = [.. action.ChosenModes, Prefix + x.ToString(CultureInfo.InvariantCulture)] };
    }
}

/// <summary>The {X} of an activation cost: X (times the symbols) generic mana, X announced in the activation's choices.</summary>
internal sealed record XManaCost(int Symbols) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => Symbols == 2 ? "{X}{X}" : "{X}";
}

/// <summary>Runs the activation's program for the X its activation announced.</summary>
internal sealed class AnnouncedXActivationEffect(string text, Func<int, IReadOnlyList<IEffect>?> program) : EffectComponent
{
    public override string Id => "announced-x-activation:" + text;

    /// <summary>The program the activation runs for an announced <paramref name="x"/>, or null where that X reads nothing.</summary>
    internal IReadOnlyList<IEffect>? ProgramFor(int x) => program(x);

    /// <summary>X = 0 is offered where it still does something: "with mana value X or less" also takes tokens (CR 107.3).</summary>
    internal bool AllowsZero => program(0) is { Count: > 0 } zero && zero.All(effect => effect is DestroyEachTypeManaValueAtMostEffect);

    public override string Describe() => program(2) is { } sample
        ? string.Join(", ", sample.Select(effect => effect.Describe())) + " (X announced)"
        : text;

    public override void Resolve(EffectContext context)
    {
        if (!XCostActivation.TryRead(context.Resolution.ChosenModes, out var x) || x < (AllowsZero ? 0 : 1) || program(x) is not { } effects)
        {
            context.Runtime.Log("The ability does nothing for the announced X.");
            return;
        }
        foreach (var effect in effects) EffectExecutor.Execute(effect, context);
    }
}
