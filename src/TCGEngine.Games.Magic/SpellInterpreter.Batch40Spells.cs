// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYour opponents can't cast spells this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch40Silence();

    [GeneratedRegex(@"\AReturn target spell or creature to its owner's hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch40Unsubstantiate();

    [GeneratedRegex(@"\A(?<who>.+) deals damage to target creature equal to the number of creatures you control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch40Outnumber();

    private static bool IsBatch40SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Arcane"));

    private static bool TryReadBatch40Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch40SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch40Silence().IsMatch(text))
        {
            ability = Program([], [new SilenceOpponentsThisTurnEffect()]);
            return true;
        }
        if (Batch40Unsubstantiate().IsMatch(text))
        {
            ability = Program([new SpellOrCreatureTargetSpec()], [new ReturnSpellOrCreatureToHandEffect()]);
            return true;
        }
        if (Batch40Outnumber().Match(text) is { Success: true } outnumber
            && IsBatch22Source(outnumber.Groups["who"].Value, definition.Name))
        {
            ability = Program([MagicTargets.Creature], [new DamageTargetEffect(new CountCreaturesYouControl())]);
            return true;
        }
        return false;
    }
}

/// <summary>"Your opponents can't cast spells this turn." (Silence): each opponent's resource stamp is this turn's number.</summary>
internal sealed class SilenceOpponentsThisTurnEffect : EffectComponent
{
    internal const string ResourceKey = "magic.silence-turn";
    public override string Id => "silence-opponents-this-turn";
    public override string Describe() => "your opponents can't cast spells this turn";

    public override void Resolve(EffectContext context)
    {
        var stamp = context.State.TurnNumber;
        foreach (var player in context.State.Players)
            if (player.Id != context.Controller && !player.HasLost)
                context.State.Player(player.Id).Resources.Set(ResourceKey, stamp);
        context.Log("Your opponents can't cast spells this turn.");
    }

    internal static bool Bars(MatchState state, PlayerId player) =>
        state.TurnNumber > 0 && state.Player(player).Resources[ResourceKey] == state.TurnNumber;
}

/// <summary>"Target spell or creature": one object chosen from the stack or from the battlefield's creatures.</summary>
public sealed class SpellOrCreatureTargetSpec : ISpellOrPermanentTarget
{
    public string Describe() => "target spell or creature";

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        state.Battlefields.Where(card => IsLegalTarget(state, card.Id, chooser)).Select(card => card.Id).ToArray();

    public bool IsLegalTarget(MatchState state, CardInstanceId id, PlayerId chooser) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);

    public IReadOnlyList<StackItemId> GetLegalStackTargets(MatchState state, PlayerId chooser) =>
        state.Stack.Where(entry => entry.Kind == StackItemKind.Spell && !entry.Countered).Select(entry => entry.Id).ToArray();
}

internal sealed class ReturnSpellOrCreatureToHandEffect : EffectComponent
{
    public override string Id => "return-target-spell-or-creature-to-hand";
    public override string Describe() => "return target spell or creature to its owner's hand";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.StackTargets.Count > 0)
            new ReturnSpellToHandEffect().Resolve(context);
        else
            new ReturnToHandEffect().Resolve(context);
    }
}
