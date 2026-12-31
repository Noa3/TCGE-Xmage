// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static readonly string[] Batch57Colors = ["white", "blue", "black", "red", "green"];

    private static bool IsBatch57SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TargetsPermanentControlledBy(MatchState state, StackEntry entry, PlayerId chooser) =>
        entry.Resolution.Targets.Any(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.Controller == chooser);

    private static bool TargetsCreature(MatchState state, StackEntry entry) =>
        entry.Resolution.Targets.Any(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));

    private static bool TryReadBatch57Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch57SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(StackTargetSpec target, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                [target], effects, definition.OracleText);

        if (text == "Counter target spell that targets a permanent you control.")
        {
            ability = Program(new StackTargetSpec("target spell that targets a permanent you control",
                chooserFilter: (state, chooser, entry) => entry is { Kind: StackItemKind.Spell, Countered: false }
                    && TargetsPermanentControlledBy(state, entry, chooser)), [new CounterTargetSpellEffect()]);
            return true;
        }
        if (text == "Counter target instant or Aura spell that targets a permanent you control.")
        {
            ability = Program(new StackTargetSpec("target instant or Aura spell that targets a permanent you control",
                chooserFilter: (state, chooser, entry) => entry is { Kind: StackItemKind.Spell, Countered: false }
                    && MagicRules.StackSpellTypes(state, entry) is { } types
                    && (types.Contains(MagicCardTypes.Instant, StringComparer.OrdinalIgnoreCase)
                        || types.Contains("Aura", StringComparer.OrdinalIgnoreCase))
                    && TargetsPermanentControlledBy(state, entry, chooser)), [new CounterTargetSpellEffect()]);
            return true;
        }
        if (text == "Counter target spell that targets a player.")
        {
            ability = Program(new StackTargetSpec("target spell that targets a player",
                (_, entry) => entry is { Kind: StackItemKind.Spell, Countered: false }
                    && entry.Resolution.PlayerTargets.Count > 0), [new CounterTargetSpellEffect()]);
            return true;
        }
        if (text == "Counter target spell that targets a creature.")
        {
            ability = Program(new StackTargetSpec("target spell that targets a creature",
                (state, entry) => entry is { Kind: StackItemKind.Spell, Countered: false } && TargetsCreature(state, entry)),
                [new CounterTargetSpellEffect()]);
            return true;
        }
        if (text == "Counter target blue instant spell.")
        {
            ability = Program(new StackTargetSpec("target blue instant spell",
                (state, entry) => entry is { Kind: StackItemKind.Spell, Countered: false }
                    && MagicRules.StackSpellTypes(state, entry) is { } types
                    && types.Contains(MagicCardTypes.Instant, StringComparer.OrdinalIgnoreCase)
                    && MagicRules.StackSpellHasColor(state, entry, "blue")), [new CounterTargetSpellEffect()]);
            return true;
        }
        if (text == "Counter target spell if it shares a color with a creature you control.")
        {
            ability = Program(new StackTargetSpec("target spell if it shares a color with a creature you control",
                chooserFilter: (state, chooser, entry) => entry is { Kind: StackItemKind.Spell, Countered: false }
                    && Batch57Colors.Any(color => MagicRules.StackSpellHasColor(state, entry, color)
                        && state.Battlefields.Any(card => card.Controller == chooser
                            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                            && MagicRules.HasCurrentColor(state, card.Id, color)))),
                [new CounterTargetSpellEffect()]);
            return true;
        }
        return false;
    }
}
