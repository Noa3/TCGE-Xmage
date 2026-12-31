// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile target creature. Its controller creates a 1/1 colorless Shapeshifter
/// creature token with changeling." (Crib Swap; older printings: "puts a ...
/// token onto the battlefield"): the exiled creature's controller gets the
/// token, whoever cast the spell.
/// </summary>
internal static class CribSwapRecipe
{
    internal const string Text =
        "Exile target creature. Its controller puts a 1/1 colorless Shapeshifter creature token with changeling onto the battlefield.";
    internal const string CreatesText =
        "Exile target creature. Its controller creates a 1/1 colorless Shapeshifter creature token with changeling.";

    internal static bool Matches(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Text || field.Trim() == CreatesText);
}

internal sealed class CribSwapEffect : EffectComponent
{
    internal static readonly TokenDefinitionSpec ShapeshifterToken =
        TokenDefinitionReader.Read("Create a 1/1 colorless Shapeshifter creature token with changeling.")
        ?? throw new InvalidOperationException("The Shapeshifter token is unreadable.");

    public override string Id => "crib-swap";
    public override string Describe() =>
        "exile target creature; its controller creates a 1/1 colorless Shapeshifter token with changeling";

    public override void Resolve(EffectContext context)
    {
        var target = context.TargetOrNull(0);
        if (target is null)
        {
            context.Log("Crib Swap had no legal target.");
            return;
        }
        var recipient = target.Controller;
        context.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Exile, target.Owner));
        if (recipient.IsValid)
            context.Runtime.CreateBattlefieldTokensTogether(ShapeshifterToken.DefinitionId, recipient, 1);
        context.Log($"{MagicCardNames.Name(context, target)} is exiled; its controller creates a Shapeshifter token.");
    }
}
