// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Blink spells. "Exile up to two target creatures you control, then return those cards to the battlefield under their owner's
/// control." (Displace; Illusionist's Stratagem adds "Draw a card."): each target is exiled and comes back as a new object
/// (CR 400.7, 406.7). "Exile each creature you control. Return those cards to the battlefield under their owner's control at the
/// beginning of the next end step." (Ghostway) is the untargeted delayed form (<see cref="BlinkEachEffect"/>, CR 603.7).
/// Tokens and Auras do not come back (CR 111.7, 303.4g), as for <see cref="FlickerEffect"/>.
/// </summary>
public static partial class SpellInterpreter
{
    private const string BlinkTail = ", then return those cards to the battlefield under their owner's control.";

    [GeneratedRegex(@"\AExile up to (?<n>two|three|four) target creatures you control" + @", then return those cards to the battlefield under their owner's control\.(?<draw> Draw a card\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex BlinkTargets();

    private const string GhostwayText = "Exile each creature you control. Return those cards to the battlefield under their owner's control at the beginning of the next end step.";

    private static ICardAbility? WithBlink(CardDefinition own, MagicMana.ManaCost? cost)
    {
        if (!(own.HasType(MagicCardTypes.Instant) || own.HasType(MagicCardTypes.Sorcery)) || !IsPrintedProgram(own) || !IsPrintedRowOrMode(own)
            || ProgramText(own) is not { } programText) return null;
        var text = programText.Trim();
        var price = new MagicManaCost(cost ?? new MagicMana.ManaCost(own.ManaValue, Array.Empty<MagicColors>()));
        if (text == GhostwayText)
            return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [price], [], [new BlinkEachEffect()], own.OracleText);
        if (BlinkTargets().Match(text) is not { Success: true } match) return null;
        var count = Number(match.Groups["n"].Value);
        IEffect[] effects = match.Groups["draw"].Success
            ? [new EachTargetEffect(count, [new FlickerEffect(yourControl: false, delayed: false)]), new DrawCardsEffect(1)]
            : [new EachTargetEffect(count, [new FlickerEffect(yourControl: false, delayed: false)])];
        return new ActivatedAbility($"{own.Id}:spell", $"Cast {own.Name}", [price],
            [new UpToTargetsSpec(MagicTargets.CreatureYouControl, count, 0)], effects, own.OracleText);
    }
}

/// <summary>"Exile each creature you control. Return those cards ... at the beginning of the next end step.": all are exiled together.</summary>
internal sealed class BlinkEachEffect : EffectComponent
{
    public override string Id => "blink-each:next-end-step";
    public override string Describe() => "exile each creature you control; return them under their owners' control at the beginning of the next end step";

    public override void Resolve(EffectContext ctx)
    {
        var creatures = ctx.State.Battlefields
            .Where(card => card.Controller == ctx.Controller && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        foreach (var id in creatures) ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, ctx.State.Cards.Get(id).Owner));
        // The return is due at the next end step: this turn's, unless it is already the end step or later (CR 603.7).
        var due = ctx.State.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup) ? checked(ctx.State.TurnNumber + 1) : ctx.State.TurnNumber;
        foreach (var id in creatures)
            if (ctx.State.Cards.TryGet(id) is { } card && card.Zone.Kind == ZoneKind.Exile && Flicker.CanReturn(ctx.State, card))
                card.Tags.Add(Flicker.Return(due));
    }
}
