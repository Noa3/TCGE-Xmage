// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?<operation>Destroy|Exile) target (?<subject>creature or (?<alternative>planeswalker|enchantment|land)|artifact, enchantment, or land|(?<mixed>artifact, creature, or land)|(?<artifactCreature>artifact or creature)|(?<noncreature>artifact|enchantment) or land)\.(?<selfDamage> (?<damageSource>[^.$]+) deals 3 damage to you\.)?(?<gain> You gain (?<gainAmount>1|2) life\.)?(?<lose> You lose (?<loseAmount>\d+) life\.)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex CreatureUnionDestructionText();

    [GeneratedRegex(@"\A(?:Destroy target (?:creature or (?:planeswalker|enchantment|land)|artifact, (?:enchantment|creature), or land|artifact or creature|(?:artifact|enchantment) or land)|Exile target creature or (?:enchantment|planeswalker))\b", RegexOptions.IgnoreCase)]
    private static partial Regex CreatureUnionDestructionStart();

    private static bool TryReadCreatureUnionDestruction(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!CreatureUnionDestructionStart().IsMatch(text)) return false;
        var match = CreatureUnionDestructionText().Match(text);
        if (!match.Success) return true; // Own and refuse unimplemented restrictions or tails.
        var noncreature = match.Groups["noncreature"].Value.ToLowerInvariant();
        // Arcane is a spell subtype, not permission to accept Adventure/Omen or arbitrary extra types.
        var arcane = noncreature == "artifact" && definition.Types.Count == 2
            && definition.HasType(MagicCardTypes.Sorcery) && definition.HasType("Arcane");
        // An Adventure face read through its selected-program contract (Swift End) is one spell type plus its layout word.
        var adventure = definition.Types.Count == 2 && definition.Extra.ContainsKey(Adventure.SelectedKey)
            && definition.Types.Contains("Adventure", StringComparer.Ordinal)
            && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery));
        if (definition.Types.Count != 1 && !arcane && !adventure) return true;
        // The life-loss tail stands alone: with a gain or self-damage tail the printed program is a different one (refused below as before).
        if (match.Groups["lose"].Success && (match.Groups["gain"].Success || match.Groups["selfDamage"].Success)) return true;
        var mixed = match.Groups["mixed"].Success;
        var artifactCreature = match.Groups["artifactCreature"].Success;
        var gainsLife = match.Groups["gain"].Success;
        var includesCreature = artifactCreature || mixed || match.Groups["alternative"].Success;
        var alternative = match.Groups["alternative"].Value.ToLowerInvariant() switch
        {
            "planeswalker" => MagicCardTypes.Planeswalker,
            "land" => MagicCardTypes.Land,
            _ => MagicCardTypes.Enchantment,
        };
        var exile = match.Groups["operation"].Value.Equals("exile", StringComparison.OrdinalIgnoreCase);
        var exileWalker = exile && alternative == MagicCardTypes.Planeswalker;
        if (gainsLife && !artifactCreature && !exileWalker) return true;
        if (exileWalker)
        {
            if (!definition.HasType(MagicCardTypes.Instant) || !MagicPrintedManaCost.IsSupported(definition)
                || definition.PrintedManaCost != "{2}{B}{B}" || match.Groups["selfDamage"].Success
                || (gainsLife && match.Groups["gainAmount"].Value != "2")) return true;
        }
        else if (exile && (alternative != MagicCardTypes.Enchantment || !MagicPrintedManaCost.IsSupported(definition))) return true;
        if (artifactCreature)
        {
            if (exile || !definition.HasType(MagicCardTypes.Sorcery) || !MagicPrintedManaCost.IsSupported(definition)
                || definition.PrintedManaCost != "{1}{B}{G}" || match.Groups["selfDamage"].Success
                || !gainsLife || match.Groups["gainAmount"].Value != "1") return true;
        }
        else if (mixed)
        {
            if (exile || !definition.HasType(MagicCardTypes.Sorcery) || !MagicPrintedManaCost.IsSupported(definition)
                || definition.PrintedManaCost != "{2}{R}{R}" || !match.Groups["selfDamage"].Success
                || !string.Equals(match.Groups["damageSource"].Value, definition.Name, StringComparison.Ordinal)) return true;
        }
        else if (match.Groups["selfDamage"].Success) return true;
        else if (noncreature.Length > 0)
        {
            if (exile || !definition.HasType(MagicCardTypes.Sorcery) || !MagicPrintedManaCost.IsSupported(definition)
                || (noncreature, arcane, definition.PrintedManaCost) is not
                    (("artifact", false, "{3}{R}") or ("artifact", true, "{2}{R}{R}") or ("enchantment", false, "{3}{G}"))) return true;
        }
        else if ((!includesCreature || alternative == MagicCardTypes.Land)
            && (exile || !MagicPrintedManaCost.IsSupported(definition)
                || (includesCreature ? definition.PrintedManaCost is not ("{2}{B}{R}" or "{3}{R}{R}")
                    : definition.PrintedManaCost != "{2}{G}{G}"))) return true;
        // This is one union target, not a mode chosen at casting and not two separate targets.
        var target = new TargetSpec($"target {match.Groups["subject"].Value.ToLowerInvariant()}", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield) return false;
            if (card.IsFaceDown) return includesCreature; // Ignore private printed types of the modeled concealed creature.
            var current = state.Cards.GetDefinition(id);
            if (artifactCreature) return current.HasType(MagicCardTypes.Artifact) || current.HasType(MagicCardTypes.Creature);
            if (mixed) return current.HasType(MagicCardTypes.Artifact) || current.HasType(MagicCardTypes.Creature)
                || current.HasType(MagicCardTypes.Land);
            if (noncreature.Length > 0) return current.HasType(MagicCardTypes.Land)
                || current.HasType(noncreature == "artifact" ? MagicCardTypes.Artifact : MagicCardTypes.Enchantment);
            return current.HasType(alternative) || (includesCreature ? current.HasType(MagicCardTypes.Creature)
                : current.HasType(MagicCardTypes.Artifact) || current.HasType(MagicCardTypes.Land));
        });
        var effects = new List<IEffect> { exile ? new ExileEffect() : new DestroyEffect() };
        if (gainsLife) effects.Add(new ChangeLifeEffect(exileWalker ? 2 : 1));
        else if (mixed) effects.Add(new DamagePlayerEffect(3, "you"));
        // "Destroy target creature or planeswalker. You lose 2 life." (Swift End): the caster loses after the destruction.
        if (match.Groups["lose"].Success && int.TryParse(match.Groups["loseAmount"].Value, out var loseAmount) && loseAmount > 0)
            effects.Add(new ChangeLifeEffect(-loseAmount));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, effects, definition.OracleText);
        return true;
    }
}
