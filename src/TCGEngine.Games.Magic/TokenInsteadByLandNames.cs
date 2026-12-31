// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Create &lt;token&gt;. If you control N or more lands with different names, create &lt;other token&gt; instead." (The Necrobloom's
/// landfall): one token, replaced by the other when the controller's lands carry at least N different names on resolution
/// (CR 608.2c, 614.1a for the "instead"; names per CR 201.2, so the five basic lands count five).
/// </summary>
internal sealed partial class TokenInsteadByLandNamesEffect(string normalTokenId, string insteadTokenId, int landNames) : EffectComponent, IDeclaresCardDependency
{
    public IEnumerable<string> DefinitionIds => [normalTokenId, insteadTokenId];
    public override string Id => $"token-instead-land-names:{landNames}:{normalTokenId}:{insteadTokenId}";
    public override string Describe() => $"create a token; if you control {landNames} or more lands with different names, create another token instead";

    internal static int DifferentLandNames(MatchState state, PlayerId controller) =>
        state.Battlefields.Where(card => card.Controller == controller && MagicRules.IsCurrentLand(state, card))
            .Select(card => state.Cards.GetDefinition(card.Id).Name).Distinct(StringComparer.Ordinal).Count();

    public override void Resolve(EffectContext ctx) =>
        new CreateTokenEffect(DifferentLandNames(ctx.State, ctx.Controller) >= landNames ? insteadTokenId : normalTokenId).Resolve(ctx);

    [GeneratedRegex(@"\Acreate (?<a>an? .+? token)\. If you control (?<n>[a-z]+|\d+) or more lands with different names, create (?<b>an? .+? token) instead\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static TokenInsteadByLandNamesEffect? Read(string text)
    {
        if (Sentence().Match(text) is not { Success: true } match
            || ExactTriggerBody.Number(match.Groups["n"].Value) is not { } n || n < 2) return null;
        return TokenDefinitionReader.Read("Create " + match.Groups["a"].Value + ".") is { } normal
            && TokenDefinitionReader.Read("Create " + match.Groups["b"].Value + ".") is { } instead
            ? new TokenInsteadByLandNamesEffect(normal.DefinitionId, instead.DefinitionId, n) : null;
    }
}
