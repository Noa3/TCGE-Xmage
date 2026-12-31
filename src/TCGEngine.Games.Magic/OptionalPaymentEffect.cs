// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "you may pay &lt;mana&gt;. If you do, &lt;instructions&gt;." as the whole body of a trigger or activation: on resolution its
/// controller gets a mana-payment question (or declines); the resolution waits on the stack (suspended) and, if paid, the
/// instructions run (CR 117.3, 608.2c).
/// </summary>
internal sealed partial class OptionalPaymentEffect(MagicMana.ManaCost cost, string costText, IReadOnlyList<IEffect> inner, bool unless = false,
    bool cumulative = false, bool eventPayer = false, bool capAtEventAmount = false, bool sourcePowerCost = false) : EffectComponent
{
    /// <summary>"{X}, where X is ~'s power" (Esper Sentinel): the cost is generic mana equal to the source's power when the question is asked (CR 608.2h).</summary>
    internal bool SourcePowerCost { get; } = sourcePowerCost;

    /// <summary>Ward is the one event-payer question whose instructions counter the payer's own spell or ability.</summary>
    private bool IsWard => EventPayer && Inner.Any(effect => effect is CounterWardedTargeterEffect);

    /// <summary>"&lt;instructions&gt; unless that player pays" (Esper Sentinel, Smothering Tithe): the event's player pays, the controller gets the instructions on a decline.</summary>
    private bool EventUnless => EventPayer && Unless && !IsWard;
    /// <summary>Two-color hybrid symbols in the cost ("{W/B}", CR 107.4e): every split of them may pay (same total).</summary>
    internal bool Hybrid => HybridMana.Has(CostText);

    /// <summary>"X is less than or equal to the amount of life you gained" (Well of Lost Dreams):
    /// the announced X may not exceed the triggering event's amount.</summary>
    internal bool CapAtEventAmount { get; } = capAtEventAmount;

    /// <summary>An {X} in the cost ("you may pay {X}{W}{U}{B}", Elenda and Azor): X is announced
    /// with the payment; the stored cost is the fixed part and each affordable X is payable.</summary>
    internal bool VariableX => CostText.Contains("{X}", StringComparison.Ordinal);

    /// <summary>The concrete costs that pay this payment: the cost itself, or one per split of its hybrid symbols,
    /// or one per announced X the payer can afford (capped at <paramref name="eventAmountCap"/> when the payment is event-capped).</summary>
    internal IEnumerable<MagicMana.ManaCost> PayableCosts(MatchState state, PlayerId payer, CardInstanceId source, int? eventAmountCap = null)
    {
        if (SourcePowerCost) return [CostFor(state, source)];
        if (Hybrid && !Cumulative)
            return HybridMana.Choices(CostText).Select(choice => HybridMana.Cost(CostText, choice)).OfType<MagicMana.ManaCost>();
        if (VariableX && !Cumulative)
        {
            var limit = LargestX(eventAmountCap);
            var payable = new List<MagicMana.ManaCost>();
            for (var x = 0; x <= limit; x++)
            {
                var concrete = new MagicMana.ManaCost(Cost.Value + x, Cost.Colors);
                if (MagicMana.HasPayment(state, payer, concrete)) payable.Add(concrete);
                else if (x > 0) break; // a larger X only costs more generic mana
            }
            return payable;
        }
        return [CostFor(state, source)];
    }

    private static int LargestX(int? eventAmountCap) => eventAmountCap is { } cap ? Math.Min(100, Math.Max(0, cap)) : 100;

    /// <summary>The cost and the payment a chosen option names, or null when it pays none of <see cref="PayableCosts"/>.</summary>
    /// <remarks>An announced X follows from the amount paid, so the other values of X are not tried one by one for every option.</remarks>
    internal (MagicMana.ManaCost Cost, ManaPayment Payment)? PaidWith(MatchState state, PlayerId payer, CardInstanceId source, string optionId, int? eventAmountCap = null)
    {
        IEnumerable<MagicMana.ManaCost> costs;
        if (VariableX && !SourcePowerCost && !Hybrid && !Cumulative)
        {
            if (MagicMana.PaidGeneric(optionId) is not { } paid || paid < Cost.Value || paid - Cost.Value > LargestX(eventAmountCap)) return null;
            costs = [new MagicMana.ManaCost((int)paid, Cost.Colors)];
        }
        else costs = PayableCosts(state, payer, source, eventAmountCap);
        foreach (var cost in costs)
            if (MagicMana.ReadPayment(state, payer, cost, optionId) is { } payment) return (cost, payment);
        return null;
    }

    /// <summary>The event's player pays (ward: the controller of the targeting spell or ability), not the controller.</summary>
    internal bool EventPayer { get; } = eventPayer;

    internal PlayerId? PayerOf(AbilityResolution resolution) => EventPayer ? resolution.EventController?.Player : resolution.Controller;
    /// <summary>Cumulative upkeep (CR 702.24): an age counter first, then the cost once for each age counter.</summary>
    internal bool Cumulative { get; } = cumulative;
    /// <summary>"&lt;instructions&gt; unless you pay &lt;mana&gt;": the instructions run when the payment is declined.</summary>
    internal bool Unless { get; } = unless;
    internal const string Prefix = "magic.optional-payment:";
    internal MagicMana.ManaCost Cost { get; } = cost;
    internal string CostText { get; } = costText;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;

    public override string Id => (IsWard ? "ward:" : EventUnless ? (SourcePowerCost ? "event-unless-power:" : "event-unless:") : Cumulative ? "cumulative-upkeep:" : Unless ? "unless-pay:" : "may-pay:") + CostText + ":"
        + string.Join("+", Inner.Select(effect => effect.Id)) + (CapAtEventAmount ? ":cap-event-amount" : "");
    public override string Describe() => EventUnless
        ? string.Join(" and ", Inner.Select(effect => effect.Describe())) + $" unless that player pays {CostText}"
        : Unless
        ? string.Join(" and ", Inner.Select(effect => effect.Describe())) + $" unless you pay {CostText}"
        : $"you may pay {CostText}; if you do, " + string.Join(" and ", Inner.Select(effect => effect.Describe()));
    internal string Prompt => Unless
        ? $"Pay {CostText}, or else: " + string.Join(", ", Inner.Select(effect => effect.Describe())) + "."
        : $"You may pay {CostText}. If you do: " + string.Join(", ", Inner.Select(effect => effect.Describe())) + ".";

    private static int AgeOf(MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source)?.CounterTotal(MagicCounters.Age) ?? 0;

    /// <summary>The cost to pay now: the printed cost, or for cumulative upkeep that cost once per age counter.</summary>
    internal MagicMana.ManaCost CostFor(MatchState state, CardInstanceId source)
    {
        if (SourcePowerCost)
            return new MagicMana.ManaCost(state.Cards.TryGet(source) is { } powered ? Math.Max(0, MagicRules.PowerOf(state, powered)) : 0, []);
        if (!Cumulative) return Cost;
        var age = AgeOf(state, source);
        return new MagicMana.ManaCost(Cost.Value * age, [.. Enumerable.Repeat(Cost.Colors, age).SelectMany(colors => colors)]);
    }

    internal string PromptFor(MatchState state, CardInstanceId source) => EventUnless
        ? $"Pay {CostFor(state, source).Describe()}? If you do not, the controller of {(state.Cards.TryGet(source) is { } unlessSource ? state.Cards.GetDefinition(unlessSource.Id).Name : "this permanent")} will: {string.Join(", ", Inner.Select(effect => effect.Describe()))}."
        : IsWard
        ? $"Ward: pay {CostText}, or your spell or ability that targets {(state.Cards.TryGet(source) is { } warded ? state.Cards.GetDefinition(warded.Id).Name : "this permanent")} is countered."
        : Cumulative
        ? $"Cumulative upkeep: pay {CostText} for each age counter ({AgeOf(state, source)}), or sacrifice this permanent."
        : Prompt;

    internal static string Key(long resolution) => FormattableString.Invariant($"{Prefix}{resolution}");
    internal static bool IsQuestion(string? key) => key?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal DecisionOption[] Options(MatchState state, PlayerId payer, CardInstanceId source, int? eventAmountCap = null)
    {
        // Every value of X shares one list, so a pool that affords many of them shows fewer ways to pay each.
        var costs = PayableCosts(state, payer, source, eventAmountCap).ToArray();
        var each = MagicMana.ListedPayments / Math.Max(1, costs.Length);
        return MagicPayment.Options(costs.SelectMany(cost => MagicMana.PaymentOptions(state, payer, cost, each))
                .GroupBy(MagicPayment.PaymentId).Select(group => group.First()).ToArray())
            .Select(option => option.Id == DecisionOptions.Decline ? option with { Label = "Do not pay" } : option).ToArray();
    }

    public override void Resolve(EffectContext context)
    {
        var source = context.Resolution.Source;
        if (Cumulative)
        {
            if (context.State.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield }) return;
            context.Runtime.AddCounter(source, MagicCounters.Age, 1);
        }
        if (PayerOf(context.Resolution) is not { } payer || !context.State.TryGetPlayer(payer, out var paying) || paying.HasLost) return;
        var id = context.Runtime.NewDecisionId();
        var prompt = PromptFor(context.State, source);
        context.Resolution.SuspendForDecision(id);
        context.State.OpenPayment(id, new PendingPayment(payer, CostFor(context.State, source).TotalRequired, prompt,
            context.Resolution.Id.Value));
        context.Runtime.CreateDecision(new DecisionRequest(id, payer, DecisionKind.PayMana, prompt,
            Options(context.State, payer, source, CapAtEventAmount ? EventAmount.Of(context.Resolution) : null), 1, 1, Key(context.Resolution.Id.Value)));
    }

    [GeneratedRegex(@"\Ayou may pay (?<cost>(?:\{(?:[0-9WUBRGX]|[WUBRG]/?[WUBRG])\})+)\. If you do, (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    /// <summary>Reads the body (without its final period) through <paramref name="read"/> for the instructions.</summary>
    internal static OptionalPaymentEffect? Read(string text, Func<string, IReadOnlyList<IEffect>?> read)
    {
        if (Sentence().Match(text) is not { Success: true } match || ParseCost(match.Groups["cost"].Value) is not { } cost
            || (!match.Groups["cost"].Value.Contains("{X}", StringComparison.Ordinal) && cost.TotalRequired == 0)) return null;
        var rest = match.Groups["rest"].Value;
        var lowered = char.ToLowerInvariant(rest[0]) + rest[1..];
        // With an {X} in the cost the announced X is in scope for the instructions ("draw X
        // cards" after paying {X}{W}{U}{B}); the bare clause reads nowhere else.
        var inner = read(lowered + ".")
            ?? (match.Groups["cost"].Value.Contains("{X}", StringComparison.Ordinal) ? ReadAnnouncedXClauses(lowered) : null);
        return inner is { Count: > 0 }
            && inner.All(effect => effect is not (OptionalTriggerEffect or OptionalPaymentEffect or EntryScryEffect or SurveilEffect
                or ProliferateEffect or ResolutionChoiceEffect or EachPlayerSacrificeEffect or EventPlayerSacrificeEffect
                or EntryLibrarySearchEffect { NamedCards.Count: > 0 }))
            ? new OptionalPaymentEffect(cost, match.Groups["cost"].Value, inner) : null;
    }

    /// <summary>"draw X cards" / "you gain X life" / "create X ... tokens" (and their "and"
    /// compounds) at the announced X.</summary>
    private static IReadOnlyList<IEffect>? ReadAnnouncedXClauses(string rest)
    {
        var effects = new List<IEffect>();
        foreach (var clause in rest.Split(" and "))
        {
            switch (clause)
            {
                case "draw X cards": effects.Add(new DrawCardsEffect(new AnnouncedXValue())); break;
                case "you gain X life": effects.Add(new ChangeLifeEffect(new AnnouncedXValue())); break;
                default:
                    if (CreateXToken(clause) is { } token) effects.Add(token);
                    else return null;
                    break;
            }
        }
        return effects.Count > 0 ? effects : null;
    }

    [GeneratedRegex(@"\A(?:create|put) X (?<spec>.+?)(?: tokens?)?(?: onto the battlefield)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreateXTokenSentence();

    /// <summary>"create X 1/1 white Soldier creature tokens" at the announced X: the token
    /// sentence singularized onto the ordinary token reader.</summary>
    private static IEffect? CreateXToken(string clause)
    {
        if (CreateXTokenSentence().Match(clause) is not { Success: true } match) return null;
        var spec = match.Groups["spec"].Value.Trim();
        if (!spec.EndsWith("token", StringComparison.Ordinal)) spec += " token";
        return TokenDefinitionReader.Read("Create a " + spec + ".") is { } token
            ? new CreateTokenEffect(token.DefinitionId, new AnnouncedXValue())
            : null;
    }

    [GeneratedRegex(@"\Asacrifice (?<who>.+?) unless you pay (?<cost>(?:\{[0-9WUBRG]\})+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex SacrificeUnless();

    [GeneratedRegex(@"\A(?<rest>.+?) unless you pay (?<cost>(?:\{(?:[0-9WUBRG]|[WUBRG]/?[WUBRG])\})+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex UnlessSentence();

    /// <summary>"&lt;instructions&gt; unless you pay &lt;mana&gt;" (the body without its final period): the instructions run when the payment is declined.</summary>
    internal static OptionalPaymentEffect? ReadUnless(string text, Func<string, IReadOnlyList<IEffect>?> read)
    {
        if (UnlessSentence().Match(text) is not { Success: true } match
            || ParseCost(match.Groups["cost"].Value) is not { TotalRequired: > 0 } cost) return null;
        var rest = match.Groups["rest"].Value.Trim();
        if (rest.Length == 0) return null;
        var inner = read(char.ToLowerInvariant(rest[0]) + rest[1..] + ".");
        return inner is { Count: > 0 }
            && inner.All(effect => effect is not (OptionalTriggerEffect or OptionalPaymentEffect or EntryScryEffect or SurveilEffect
                or ProliferateEffect or ResolutionChoiceEffect or EachPlayerSacrificeEffect or EventPlayerSacrificeEffect
                or EntryLibrarySearchEffect { NamedCards.Count: > 0 }))
            ? new OptionalPaymentEffect(cost, match.Groups["cost"].Value, inner, unless: true) : null;
    }

    /// <summary>"sacrifice ~ unless you pay &lt;mana&gt;" (the body without its final period).</summary>
    internal static OptionalPaymentEffect? ReadSacrificeUnless(string text, Func<string, bool> isSelf) =>
        SacrificeUnless().Match(text) is { Success: true } match && isSelf(match.Groups["who"].Value)
        && ParseCost(match.Groups["cost"].Value) is { TotalRequired: > 0 } cost
            ? new OptionalPaymentEffect(cost, match.Groups["cost"].Value, [new SacrificeSourceEffect()], unless: true) : null;

    [GeneratedRegex(@"\A(?<rest>.+?) unless that player pays (?<cost>(?:\{[0-9WUBRG]\})+|\{X\}, where X is (?<who>.+?)'s power)\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventUnlessSentence();

    [GeneratedRegex(@"\Athat player may pay (?<cost>(?:\{[0-9WUBRG]\})+)\. If the player doesn't, (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex EventMayPaySentence();

    /// <summary>
    /// "&lt;instructions&gt; unless that player pays &lt;mana&gt;" and "that player may pay &lt;mana&gt;. If the player doesn't, &lt;instructions&gt;"
    /// as the whole body of a trigger whose event names a player (the caster, the drawer): that player is asked (CR 118.12a), and
    /// the controller gets the instructions on a decline. "{X}, where X is &lt;name&gt;'s power" prices by the source's power.
    /// </summary>
    internal static OptionalPaymentEffect? ReadEventUnless(string text, string cardName, Func<string, IReadOnlyList<IEffect>?> read)
    {
        string rest, costText;
        var power = false;
        if (EventUnlessSentence().Match(text) is { Success: true } unless)
        {
            var who = unless.Groups["who"];
            if (who.Success)
            {
                var name = who.Value;
                var shortName = cardName.Contains(',') ? cardName[..cardName.IndexOf(',')] : cardName;
                if (name != cardName && name != shortName && name != "this creature" && name != "~") return null;
                power = true;
                costText = "{X}";
            }
            else costText = unless.Groups["cost"].Value;
            rest = unless.Groups["rest"].Value;
        }
        else if (EventMayPaySentence().Match(text) is { Success: true } may)
        {
            costText = may.Groups["cost"].Value;
            rest = may.Groups["rest"].Value;
        }
        else return null;
        if (rest.Length == 0) return null;
        var parsed = power ? new MagicMana.ManaCost(0, []) : ParseCost(costText);
        if (parsed is not { } cost || !power && cost.TotalRequired == 0) return null;
        var inner = read(char.ToLowerInvariant(rest[0]) + rest[1..] + ".");
        return inner is { Count: > 0 }
            && inner.All(effect => effect is not (OptionalTriggerEffect or OptionalPaymentEffect or EntryScryEffect or SurveilEffect
                or ProliferateEffect or ResolutionChoiceEffect or EachPlayerSacrificeEffect or EventPlayerSacrificeEffect
                or EntryLibrarySearchEffect { NamedCards.Count: > 0 }))
            ? new OptionalPaymentEffect(cost, power ? "{X}" : costText, inner, unless: true, eventPayer: true, sourcePowerCost: power) : null;
    }

    /// <summary>Ward's body: the targeting player pays the cost or their spell or ability is countered.</summary>
    internal static OptionalPaymentEffect? Ward(string costText) =>
        ParseCost(costText) is { TotalRequired: > 0 } cost
            ? new OptionalPaymentEffect(cost, costText, [new CounterWardedTargeterEffect()], unless: true, eventPayer: true) : null;

    /// <summary>The body of cumulative upkeep: an age counter, then pay the cost per counter or sacrifice the permanent.</summary>
    internal static OptionalPaymentEffect? CumulativeUpkeep(string costText) =>
        ParseCost(costText) is { TotalRequired: > 0 } cost
            ? new OptionalPaymentEffect(cost, costText, [new SacrificeSourceEffect()], unless: true, cumulative: true) : null;

    internal static MagicMana.ManaCost? ParseCost(string symbols)
    {
        // Two-color hybrid only (a {2/W} half would change the total); the first split stands for the payment's size.
        if (HybridMana.Has(symbols))
            return Regex.IsMatch(symbols, @"\{2/?[WUBRG]\}") ? null : HybridMana.Cost(symbols, null);
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (Match symbol in Regex.Matches(symbols, @"\{([0-9WUBRG])\}"))
        {
            var text = symbol.Groups[1].Value;
            if (char.IsDigit(text[0])) generic += text[0] - '0';
            else colors.Add(text[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
            });
        }
        return new MagicMana.ManaCost(generic, colors);
    }
}
