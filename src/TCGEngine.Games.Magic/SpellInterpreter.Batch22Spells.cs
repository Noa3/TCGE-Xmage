// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\APut target (?<what>creature|nonland permanent) into its owner's library second from the top\.(?:\s+Its controller gains (?<life>\d+) life\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch22SecondFromTop();

    [GeneratedRegex(@"\A(?<who>.+?) deals damage to target player equal to the number of cards in that player's hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch22HandSizeDamage();

    [GeneratedRegex(@"\ADestroy target (?<what>artifact or enchantment|creature with defender|creature|artifact|land|permanent)\. (?<who>.+?) deals (?<n>\d+) damage to that (?<noun>artifact|creature|permanent|land)'s controller\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch22DestroyControllerDamage();

    [GeneratedRegex(@"\A(?<who>.+?) deals (?<a>\d+) damage to target player and (?<b>\d+) damage to each creature that player controls\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch22PlayerAndControlledCreatures();

    [GeneratedRegex(@"\A(?<who>.+?) deals (?<a>\d+) damage to target creature and (?<b>\d+) damage to target player\.(?<tail> Draw a card\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch22CreatureAndPlayer();

    [GeneratedRegex(@"\APrevent all damage that would be dealt to you and creatures you control this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch22SafePassage();

    private static bool IsBatch22SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.All(type => type.Equals(MagicCardTypes.Instant, StringComparison.OrdinalIgnoreCase)
            || type.Equals(MagicCardTypes.Sorcery, StringComparison.OrdinalIgnoreCase) || type.Equals("Arcane", StringComparison.OrdinalIgnoreCase));

    private static bool IsBatch22Source(string who, string name) =>
        who == name || name.Contains(',') && who == name[..name.IndexOf(',')];

    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadDestroyControllerDamageBody(string name, string body)
    {
        if (Batch22DestroyControllerDamage().Match(body.Trim()) is not { Success: true } smash
            || !IsBatch22Source(smash.Groups["who"].Value, name)
            || (smash.Groups["what"].Value, smash.Groups["noun"].Value) is not (
                ("artifact", "artifact") or ("artifact or enchantment", "permanent") or ("creature", "creature")
                or ("creature with defender", "creature") or ("land", "land") or ("permanent", "permanent"))
            || !int.TryParse(smash.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var smashDamage)
            || smashDamage <= 0) return null;
        var what = smash.Groups["what"].Value;
        ITargetSpec? target;
        if (what == "creature with defender")
        {
            if (PermanentSubject.Read("creature with defender") is not { } test) return null;
            target = new TargetSpec("target creature with defender", (state, chooser, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && test(state, card, chooser));
        }
        else if (what is "artifact or enchantment" or "creature" or "artifact" or "land" or "permanent")
            target = TargetFor(what);
        else return null;
        return ([target], [new DestroyWithFixedControllerDamageEffect(smashDamage)]);
    }

    private static bool TryReadBatch22Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch22SpellShape(definition) || !IsPrintedProgram(definition) || !IsPrintedRowOrMode(definition)) return false;
        if (ProgramText(definition) is not { } programText) return false;
        var text = programText.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch22SecondFromTop().Match(text) is { Success: true } top)
        {
            var life = 0;
            if (top.Groups["life"].Success
                && (!int.TryParse(top.Groups["life"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out life) || life <= 0))
                return false;
            var what = top.Groups["what"].Value;
            ability = Program([TargetFor(what)],
                life > 0 ? [new PutSecondFromTopWithControllerLifeEffect(life)] : [new PutSecondFromTopOfLibraryEffect()]);
            return true;
        }
        if (Batch22HandSizeDamage().Match(text) is { Success: true } hand
            && IsBatch22Source(hand.Groups["who"].Value, definition.Name))
        {
            ability = Program([new PlayerTargetSpec(false)], [new HandSizeDamageToTargetPlayerEffect()]);
            return true;
        }
        if (ReadDestroyControllerDamageBody(definition.Name, text) is { } smashBody)
        {
            ability = Program(smashBody.Targets.ToArray(), smashBody.Effects.ToArray());
            return true;
        }
        if (Batch22PlayerAndControlledCreatures().Match(text) is { Success: true } sweep
            && IsBatch22Source(sweep.Groups["who"].Value, definition.Name)
            && int.TryParse(sweep.Groups["a"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var playerDamage) && playerDamage > 0
            && int.TryParse(sweep.Groups["b"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var creatureDamage) && creatureDamage > 0)
        {
            ability = Program([new PlayerTargetSpec(false)],
                [new DamageTargetPlayerAndControlledCreaturesEffect(playerDamage, creatureDamage)]);
            return true;
        }
        if (Batch22CreatureAndPlayer().Match(text) is { Success: true } both
            && IsBatch22Source(both.Groups["who"].Value, definition.Name)
            && int.TryParse(both.Groups["a"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var creatureHit) && creatureHit > 0
            && int.TryParse(both.Groups["b"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var playerHit) && playerHit > 0)
        {
            var effects = new List<IEffect> { new DamageTargetEffect(creatureHit), new DamageTargetPlayerEffect(playerHit) };
            if (both.Groups["tail"].Success) effects.Add(new DrawCardsEffect(1));
            ability = Program([TargetFor("creature"), new PlayerTargetSpec(false)], effects.ToArray());
            return true;
        }
        if (Batch22SafePassage().IsMatch(text))
        {
            ability = Program([], [new PreventAllDamageToYouAndControlledCreaturesEffect()]);
            return true;
        }
        return false;
    }
}
