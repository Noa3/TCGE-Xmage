// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "sacrifice it at end of combat" / "destroy it at end of combat" / "return it to its owner's hand at end of combat" (CR 511.2:
/// delayed triggered abilities about the source, CR 603.7): the resolving ability creates the delayed ability
/// (<see cref="EndOfCombatDelayed"/>), which triggers as the next end of combat step begins and uses the stack.
/// </summary>
internal static partial class EndOfCombatActions
{
    [GeneratedRegex(@"\A(?<verb>sacrifice|destroy|return) (?<who>it|this creature|this permanent|.+?)(?<hand> to its owner's hand)? at end of combat\z", RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    internal static EndOfCombatSourceEffect? Read(string clause, string cardName)
    {
        if (Clause().Match(clause) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who is not ("it" or "this creature" or "this permanent") && who != cardName
            && !(cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')])) return null;
        var verb = match.Groups["verb"].Value;
        if (verb == "return" != match.Groups["hand"].Success) return null;
        return new EndOfCombatSourceEffect(verb);
    }
}

internal sealed class EndOfCombatSourceEffect(string action) : EffectComponent
{
    internal string Action { get; } = action;
    public override string Id => "end-of-combat:" + Action;
    public override string Describe() => Action switch
    {
        "sacrifice" => "sacrifice this permanent at end of combat",
        "destroy" => "destroy this permanent at end of combat",
        _ => "return this permanent to its owner's hand at end of combat",
    };

    // CR 603.7: created also when the source has already left the battlefield - it then triggers and does nothing (CR 603.7c).
    public override void Resolve(EffectContext ctx) =>
        EndOfCombatDelayed.Schedule(ctx, Action, ctx.State.Cards.TryGet(ctx.Resolution.Source) is { } source ? [source] : []);
}
