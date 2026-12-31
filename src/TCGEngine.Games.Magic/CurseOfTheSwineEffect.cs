// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile X target creatures. For each creature exiled this way, its controller
/// creates a 2/2 green Boar creature token." (Curse of the Swine): the number of
/// targets scales with the announced X, which no fixed target spec can express,
/// so the creatures are chosen on resolution (the choice lands a moment later
/// than CR 601.2c puts it, with the same exiles) and replaced by Boars under
/// each exiled creature's controller.
/// </summary>
internal static class CurseOfTheSwineRecipe
{
    internal const string Text =
        "Exile X target creatures. For each creature exiled this way, its controller puts a 2/2 green Boar creature token onto the battlefield.";
    internal const string CreatesText =
        "Exile X target creatures. For each creature exiled this way, its controller creates a 2/2 green Boar creature token.";

    internal static bool Matches(CardDefinition definition) =>
        (definition.OracleText == Text || definition.OracleText == CreatesText)
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;
}

internal sealed class CurseOfTheSwineEffect(int? fixedAmount = null) : ResolutionChoiceEffect
{
    internal static readonly TokenDefinitionSpec BoarToken =
        TokenDefinitionReader.Read("Create a 2/2 green Boar creature token.")
        ?? throw new InvalidOperationException("The Boar token is unreadable.");

    internal int? FixedAmount { get; } = fixedAmount;

    public override string Id => FixedAmount is { } n ? $"curse-of-the-swine:fixed:{n}" : "curse-of-the-swine:x";
    public override string Describe() => FixedAmount is { } n
        ? $"exile {n} target creatures; for each, its controller creates a 2/2 green Boar token"
        : "exile X target creatures; for each, its controller creates a 2/2 green Boar token";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose creatures to exile.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal override int MinSelections(int options) => 0;

    internal override int MaxSelectionsFor(MatchState state, AbilityResolution resolution, int options) =>
        Math.Min(FixedAmount ?? new AnnouncedXValue().Amount(state, resolution), options);

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var exiledByController = new Dictionary<PlayerId, int>();
        var exiled = 0;
        foreach (var id in selected)
        {
            if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) continue;
            var victim = new CardInstanceId(value);
            if (state.Cards.TryGet(victim) is not { Zone.Kind: ZoneKind.Battlefield } card
                || !MagicRules.HasCurrentType(state, victim, MagicCardTypes.Creature)) continue;
            var owner = card.Controller;
            runtime.MoveCard(victim, ZoneId.Of(ZoneKind.Exile, card.Owner));
            exiledByController[owner] = exiledByController.GetValueOrDefault(owner) + 1;
            exiled++;
        }
        foreach (var (owner, count) in exiledByController)
            runtime.CreateBattlefieldTokensTogether(BoarToken.DefinitionId, owner, count);
        runtime.Log(FormattableString.Invariant($"{exiled} creature(s) exiled and replaced by Boar tokens."));
    }
}
