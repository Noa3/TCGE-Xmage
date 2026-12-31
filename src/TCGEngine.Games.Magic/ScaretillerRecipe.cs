// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Scaretiller: "Whenever Scaretiller becomes tapped, choose one — • You may put a land card from your hand onto the battlefield
/// tapped. • Return target land card from your graveyard to the battlefield tapped." The modal trigger family
/// (OracleInterpreter.ReadModalTrigger) asks for the mode and, for the second, its target as the trigger is put on the stack
/// (CR 700.2a, 603.3c); these are the two mode bodies, read only on Scaretiller. The first picks the land on resolution (or none);
/// putting a land onto the battlefield is not playing one (CR 305.4).
/// </summary>
internal static class ScaretillerRecipe
{
    internal const string Name = "Scaretiller";

    private const string HandMode = "you may put a land card from your hand onto the battlefield tapped";
    private const string GraveyardMode = "return target land card from your graveyard to the battlefield tapped";

    /// <summary>"target land card in your graveyard": a land card its chooser owns.</summary>
    internal static readonly TargetSpec Target = new("target land card in your graveyard",
        (state, chooser, id) => MagicTargets.CardInOwnGraveyard.IsLegalTarget(state, id, chooser)
            && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land));

    private static string Plain(string body) => body.Trim().TrimEnd('.');

    internal static IReadOnlyList<IEffect>? ReadUntargeted(string body, string cardName) =>
        cardName == Name && Plain(body) == HandMode ? [new PutLandFromHandChoiceEffect(tapped: true)] : null;

    internal static TargetedBody? ReadTargeted(string body, string cardName) =>
        cardName == Name && Plain(body) == GraveyardMode ? new TargetedBody(Target, [new ReturnLandTappedEffect()]) : null;
}

/// <summary>The target land card, still in its owner's graveyard, enters the battlefield tapped under its controller's control.</summary>
internal sealed class ReturnLandTappedEffect : EffectComponent
{
    public override string Id => "return-target-land-card-tapped";

    public override string Describe() => "return target land card from your graveyard to the battlefield tapped";

    public override void Resolve(EffectContext ctx)
    {
        // CR 608.2b: a card that left the graveyard is an illegal target and nothing happens.
        if (ctx.TargetOrNull(0) is not { } card || !ScaretillerRecipe.Target.IsLegalTarget(ctx.State, card.Id, ctx.Controller))
        {
            ctx.Log("The target land card is no longer in your graveyard.");
            return;
        }
        ctx.Runtime.MoveCardToBattlefieldTapped(card.Id);
        ctx.Log($"{MagicCardNames.Name(ctx, card)} returns to the battlefield tapped.");
    }
}
