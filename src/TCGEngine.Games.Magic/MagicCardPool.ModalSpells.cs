// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.CompilerServices;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCardPool
{
    private sealed class ModalModes(IReadOnlyList<ModalSpellMode>? modes)
    {
        internal IReadOnlyList<ModalSpellMode>? Modes { get; } = modes;
    }

    private readonly ConditionalWeakTable<CardDefinition, ModalModes> _modalModes = new();
    private readonly ConditionalWeakTable<CardDefinition, ModalSpellMode> _modeByDefinition = new();
    private readonly ConditionalWeakTable<CardDefinition, Dictionary<string, ModalSpellMode>> _combinedModes = new();

    /// <summary>
    /// The printed modes of a modal instant or sorcery whose registered spell is the modal announcement, or null.
    /// Each mode definition maps back to its mode, so target specs and the stacked program follow the chosen mode.
    /// </summary>
    internal IReadOnlyList<ModalSpellMode>? ModalSpellModes(CardDefinition definition)
    {
        if (definition.Extra.ContainsKey(ModalSpells.SelectedModeKey)
            || SpellEntry(definition.Id) is not ActivatedAbility { Effects: [ModalSpellAnnouncement] }) return null;
        var entry = _modalModes.GetValue(definition, original =>
        {
            var modes = ModalSpells.ReadModes(original, GetManaCost(original));
            if (modes is not null)
                foreach (var mode in modes) _modeByDefinition.AddOrUpdate(mode.Definition, mode);
            return new ModalModes(modes);
        });
        var modes = entry.Modes is { Count: > 1 } ? entry.Modes : null;
        // A multi-mode spell is admitted when every mode reads; a combination that is not plain for a
        // combined slice is simply not offered (CombinedModalProgram returns null for it).
        return modes;
    }

    /// <summary>The combined program of several chosen modes of a modal spell, cached per combination.</summary>
    internal ModalSpellMode? CombinedModalProgram(CardDefinition original, IReadOnlyList<int> indices)
    {
        if (ModalSpellModes(original) is not { } modes) return null;
        if (indices.Count == 1) return indices[0] >= 0 && indices[0] < modes.Count ? modes[indices[0]] : null;
        var cache = _combinedModes.GetValue(original, _ => new Dictionary<string, ModalSpellMode>(StringComparer.Ordinal));
        var key = string.Join("+", indices);
        if (cache.TryGetValue(key, out var cached)) return cached;
        var combined = ModalSpells.ReadCombined(original, GetManaCost(original), modes, indices);
        if (combined is null) return null;
        _modeByDefinition.AddOrUpdate(combined.Definition, combined);
        cache.TryAdd(key, combined);
        return combined;
    }

    /// <summary>The selected mode's program for a mode definition produced by <see cref="ModalSpellModes"/>.</summary>
    internal ActivatedAbility? SelectedModalProgram(CardDefinition definition) =>
        definition.Extra.ContainsKey(ModalSpells.SelectedModeKey) && _modeByDefinition.TryGetValue(definition, out var mode)
            ? mode.Ability : null;

    private ICardAbility? FindModalStackAbility(string id, string text)
    {
        if (ModalSpells.ParseModeIds(id) is not { } parsed || Find(parsed.CardId) is not { } definition) return null;
        var program = parsed.Indices.Length == 1
            ? ModalSpellModes(definition) is { } modes && parsed.Indices[0] < modes.Count ? modes[parsed.Indices[0]] : null
            : CombinedModalProgram(definition, parsed.Indices);
        return program is not null && program.Ability.Id == id && program.Ability.Text == text ? program.Ability : null;
    }
}
