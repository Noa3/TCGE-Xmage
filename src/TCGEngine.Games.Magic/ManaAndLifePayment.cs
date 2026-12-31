// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "you may pay &lt;mana&gt; and N life. If you do, &lt;instructions&gt;." as the whole body of a trigger (Miara, Thorn of the
/// Glade): one optional payment question for the mana; paying it pays the life too (CR 119.4: only with at least N life) and
/// then runs the instructions. Declining pays nothing and does nothing.
/// </summary>
internal static partial class ManaAndLifePayment
{
    [GeneratedRegex(@"\Ayou may pay (?<cost>(?:\{[0-9WUBRG]\})+) and (?<life>[1-9][0-9]?) life\. If you do, (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    /// <summary>Reads the body (without its final period) through <paramref name="read"/> for the instructions.</summary>
    internal static OptionalPaymentEffect? Read(string text, Func<string, IReadOnlyList<IEffect>?> read)
    {
        if (Sentence().Match(text) is not { Success: true } match
            || OptionalPaymentEffect.ParseCost(match.Groups["cost"].Value) is not { TotalRequired: > 0 } cost) return null;
        var life = int.Parse(match.Groups["life"].Value, CultureInfo.InvariantCulture);
        var rest = match.Groups["rest"].Value;
        var inner = read(char.ToLowerInvariant(rest[0]) + rest[1..] + ".");
        return inner is { Count: > 0 }
            && inner.All(effect => effect is not (OptionalTriggerEffect or OptionalPaymentEffect or PayLifeThenEffect or ResolutionChoiceEffect))
            ? new OptionalPaymentEffect(cost, match.Groups["cost"].Value, [new PayLifeThenEffect(life, inner)])
            : null;
    }
}
