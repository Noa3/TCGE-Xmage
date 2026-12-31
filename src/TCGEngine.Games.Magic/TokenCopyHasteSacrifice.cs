// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class ExactActivationBody
{
    // "Put a token that's a copy of target nonlegendary creature you control onto the battlefield. That token has haste. Sacrifice it
    // at the beginning of the next end step." and "Create a token that's a copy of [another] target nonlegendary creature you control,
    // except it has haste. Sacrifice it at the beginning of the next end step." (Kiki-Jiki, Mirror Breaker; Reflection of Kiki-Jiki).
    [GeneratedRegex(@"\A(?:Put a token that's a copy of target (?<subject>nonlegendary creature you control) onto the battlefield\. That token has haste|Create a token that's a copy of (?<another>another )?target (?<subject>nonlegendary creature you control), except it has haste)\. Sacrifice it at the beginning of the next end step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TokenCopyHasHaste();

    private static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadTokenCopyHasHaste(string body)
    {
        if (TokenCopyHasHaste().Match(body.Trim()) is not { Success: true } match) return null;
        var spec = new EntryPermanentTargetSpec(match.Groups["subject"].Value);
        return ([match.Groups["another"].Success ? spec.AsAnother() : spec], [new TokenCopyHasHasteSacrificeEffect(match.Groups["another"].Success)]);
    }
}

/// <summary>
/// A token copy of the target that has haste for as long as it exists (not "until end of turn": the haste is part of the token,
/// CR 707.9a), sacrificed at the beginning of the next end step (the same end-step sacrifice mark as Cabaretti Confluence).
/// </summary>
internal sealed class TokenCopyHasHasteSacrificeEffect(bool another) : EffectComponent
{
    internal bool Another { get; } = another;
    public override string Id => Another ? "token-copy-another-has-haste-sacrifice-end-step" : "token-copy-has-haste-sacrifice-end-step";
    public override string Describe() =>
        "create a token that's a copy of target nonlegendary creature you control; it has haste; sacrifice it at the beginning of the next end step";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } copied || copied.IsFaceDown) return;
        if (Another && copied.Id == context.Resolution.Source) return;
        var token = context.Runtime.CreateToken(copied.DefinitionId, context.Controller, ZoneId.Battlefield);
        token.TurnBound.Add(new TurnBoundEffect(EntryCounterChoice.HasteKind, MagicKeywords.Haste, null));
        var due = context.State.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup)
            ? context.State.TurnNumber + 1 : context.State.TurnNumber;
        token.Tags.Add(GraveyardTokenCopyEffect.SacrificePrefix + due.ToString(CultureInfo.InvariantCulture));
        context.Log($"Create a token that's a copy of {context.State.Cards.GetDefinition(copied.Id).Name}; it has haste and is sacrificed at the beginning of the next end step.");
    }
}
