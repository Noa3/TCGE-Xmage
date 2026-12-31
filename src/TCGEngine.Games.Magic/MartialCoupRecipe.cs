// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Create X 1/1 white Soldier creature tokens. If X is 5 or more, destroy all other
/// creatures." (Martial Coup; older printings spell the first sentence with "Put ... onto the
/// battlefield"): the announced X is the token count, and at five or more every creature except
/// the Soldiers just created is destroyed. The interpreter arm reads the two printed sentences;
/// this gate joins the printed-cost support and RequiresX.</summary>
internal static class MartialCoupRecipe
{
    internal static readonly TokenDefinitionSpec Soldier =
        TokenDefinitionReader.Read("Create a 1/1 white Soldier creature token.")
        ?? throw new InvalidOperationException("The printed Soldier token could not be read.");

    internal const string CreateText =
        "Create X 1/1 white Soldier creature tokens. If X is 5 or more, destroy all other creatures.";
    internal const string PutText =
        "Put X 1/1 white Soldier creature tokens onto the battlefield. If X is 5 or more, destroy all other creatures.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Martial Coup"
        && (definition.OracleText.Contains(CreateText, StringComparison.Ordinal)
            || definition.OracleText.Contains(PutText, StringComparison.Ordinal));
}

/// <summary>Creates the announced number of Soldier tokens, then - at X = 5 or more - destroys
/// every creature on the battlefield except those tokens.</summary>
internal sealed class MartialCoupEffect : EffectComponent, IDeclaresCardDependency
{
    public IEnumerable<string> DefinitionIds { get { yield return MartialCoupRecipe.Soldier.DefinitionId; } }
    public override string Id => $"martial-coup:{MartialCoupRecipe.Soldier.DefinitionId}";
    public override string Describe() => "create X 1/1 white Soldier creature tokens; if X is 5 or more, destroy all other creatures";

    public override void Resolve(EffectContext ctx)
    {
        var x = new AnnouncedXValue().Amount(ctx.State, ctx.Resolution);
        var created = ctx.Runtime.CreateBattlefieldTokensTogether(
            MartialCoupRecipe.Soldier.DefinitionId, ctx.Controller, x).ToArray();
        foreach (var token in created)
            ctx.Log($"Create a {ctx.State.Cards.GetDefinition(token.Id).Name} token.");
        if (x < 5) return;
        var createdIds = created.Select(token => token.Id).ToHashSet();
        var victims = ctx.State.Battlefields
            .Where(card => !createdIds.Contains(card.Id)
                && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature))
            .ToArray();
        foreach (var victim in victims)
            ctx.Runtime.DestroyPermanent(victim.Id, "Martial Coup");
        ctx.Log($"Destroy all other creatures: {victims.Length} permanent(s) destroyed.");
    }
}
