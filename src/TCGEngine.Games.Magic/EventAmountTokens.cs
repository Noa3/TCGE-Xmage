// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "create that many &lt;token&gt; tokens" in a trigger whose event reports an amount (Lathril, Blade of the Elves: the combat
/// damage it dealt, CR 608.2h): the token is read by the ordinary token reader in its singular form.
/// </summary>
internal static partial class EventAmountTokens
{
    [GeneratedRegex(@"\Acreate that many (?<spec>\d+/\d+ [A-Za-z ]+? creature) tokens\z", RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    internal static EventAmountCreateTokensEffect? Read(string clause) =>
        Clause().Match(clause.Trim()) is { Success: true } match
        && TokenDefinitionReader.Read("Create a " + match.Groups["spec"].Value + " token.") is { } token
            ? new EventAmountCreateTokensEffect(token.DefinitionId)
            : null;
}

/// <summary>Creates as many tokens of one definition as the triggering event's amount.</summary>
internal sealed class EventAmountCreateTokensEffect(string tokenDefinitionId) : EffectComponent, IEventAmountEffect, IDeclaresCardDependency
{
    internal string TokenDefinitionId { get; } = tokenDefinitionId;
    public override string Id => "event-amount:create-tokens:" + TokenDefinitionId;
    public override string Describe() => "create that many tokens";
    public IEnumerable<string> DefinitionIds { get { yield return TokenDefinitionId; } }

    public override void Resolve(EffectContext ctx)
    {
        var count = EventAmount.Of(ctx.Resolution);
        if (count <= 0) return;
        new CreateTokenEffect(TokenDefinitionId, count).Resolve(ctx);
    }
}
