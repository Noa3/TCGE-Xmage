// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.ObjectModel;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A completely read printed face. This is an ability, never another registered card.</summary>
public sealed class MagicSplitSpellAbility : ICardAbility
{
    internal MagicSplitSpellAbility(CardDefinition definition, int index, ICardAbility program, string? idSuffix = null)
    {
        Definition = definition;
        Index = index;
        Id = definition.Id + ":face:" + (idSuffix ?? index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Name = program.Name;
        Text = program.Text;
        Costs = Array.AsReadOnly(program.Costs.Select(cost => cost is MagicManaCost mana
            ? (ICost)new MagicManaCost(new MagicMana.ManaCost(mana.Cost.Value,
                Array.AsReadOnly(mana.Cost.Colors.ToArray()))) : cost).ToArray());
        Targets = Array.AsReadOnly(program.Targets.ToArray());
        Effects = Array.AsReadOnly(program.Effects.ToArray());
    }

    internal CardDefinition Definition { get; }
    public int Index { get; }
    public string Choice => "magic.split.face:" + Index;
    public string Id { get; }
    public string Name { get; }
    public string Text { get; }
    public IReadOnlyList<ICost> Costs { get; }
    public IReadOnlyList<ITargetSpec> Targets { get; }
    public IReadOnlyList<IEffect> Effects { get; }
}

public sealed partial class MagicCardPool
{
    internal const string SplitCharacteristicsKey = "magic.split.faces";
    internal const string SelectedSplitFaceKey = "magic.split.selected-face";
    private readonly Dictionary<string, IReadOnlyList<MagicSplitSpellAbility>> _splitSpells = new(StringComparer.Ordinal);

    internal IReadOnlyList<MagicSplitSpellAbility>? ReadSplitSpells(CardDefinition original, MagicSplitCardFaces? faces)
    {
        if (faces is null) return null;
        var programs = new List<MagicSplitSpellAbility>();
        foreach (var face in new[] { faces.First, faces.Second })
        {
            var colors = XmageCatalogLoader.NormaliseColours(XmageCardText.ManaColorsOf(face.PrintedManaCost));
            var definition = new CardDefinition {
                Id = original.Id, Name = face.Name, Types = face.Types, OracleText = face.OracleText,
                PrintedManaCost = face.PrintedManaCost,
                ManaValue = XmageCardText.GenericOf(face.PrintedManaCost),
                ManaColors = Array.AsReadOnly(colors.ToArray()), RulesVersion = original.RulesVersion,
                Extra = new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement> {
                    [SelectedSplitFaceKey] = JsonSerializer.SerializeToElement(programs.Count) })
            };
            var program = SpellInterpreter.Read(definition, GetManaCost(definition));
            // Synchronous programs only: no resolution questions or child-resolution continuations inside a
            // face (they would park the split resolution mid-face). Everything else stays unread.
            if (program is null || program.Effects.Any(effect => effect is ResolutionChoiceEffect or OptionalTriggerEffect
                    or OptionalPaymentEffect or ChooseOneEffect or ModalSpellAnnouncement or TargetedBody)) return null;
            programs.Add(new MagicSplitSpellAbility(definition, programs.Count, program));
        }
        return Array.AsReadOnly(programs.ToArray());
    }

    internal static CardDefinition CombineSplitDefinition(CardDefinition original, MagicSplitCardFaces faces)
    {
        var cost = faces.First.PrintedManaCost + faces.Second.PrintedManaCost;
        var colors = XmageCatalogLoader.NormaliseColours(XmageCardText.ManaColorsOf(cost));
        return new CardDefinition {
            Id = original.Id, Name = original.Name, OracleText = original.OracleText, RulesText = original.RulesText,
            Types = Array.AsReadOnly(faces.First.Types.Concat(faces.Second.Types).Distinct(StringComparer.Ordinal).ToArray()),
            Keywords = original.Keywords, Tags = original.Tags, Stats = original.Stats, Costs = original.Costs,
            Abilities = original.Abilities, ManaValue = XmageCardText.GenericOf(cost),
            ManaColors = Array.AsReadOnly(colors.ToArray()), PrintedManaCost = cost,
            SetCode = original.SetCode, CollectorNumber = original.CollectorNumber, Rarity = original.Rarity,
            RulesVersion = original.RulesVersion, LocalizedNames = original.LocalizedNames,
            Extra = new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>(original.Extra) {
                [SplitCharacteristicsKey] = faces.Characteristics })
        };
    }

    internal void RegisterSplitSpells(string id, IReadOnlyList<MagicSplitSpellAbility>? programs)
    {
        _splitSpells.Remove(id);
        if (programs is not null)
        {
            _spells.Remove(id);
            _splitSpells[id] = programs;
        }
    }

    internal IReadOnlyList<MagicSplitSpellAbility>? SplitSpellsEntryOf(string id) =>
        _splitSpells.GetValueOrDefault(id);

    public IReadOnlyList<MagicSplitSpellAbility>? GetSplitSpellPrograms(string id)
    {
        if (!_semantics.TryGetValue(id, out var record) || record.SplitFaces is not { } faces
            || DefinitionEntry(id) is not { } definition || !faces.Matches(definition)
            || !_splitSpells.TryGetValue(id, out var programs) || programs.Count != 2
            || !ReferenceEquals(programs, record.SplitPrograms)
            || !ReferenceEquals(SpellEntry(id), record.Spell)
            || !TargetsEntryOf(id).SequenceEqual(record.Targets)
            || !CostsEntryOf(id).SequenceEqual(record.Costs)
            || !AbilitiesEntryOf(id).SequenceEqual(record.Abilities)) return null;
        return programs;
    }

    internal MagicSplitSpellAbility? SelectedSplitProgram(CardDefinition definition)
    {
        if (!definition.Extra.TryGetValue(SelectedSplitFaceKey, out var selected)) return null;
        if (selected.ValueKind == JsonValueKind.String && selected.GetString() == "fused")
            return FusedSplitProgram(definition);
        return selected.TryGetInt32(out var value)
            ? GetSplitSpellPrograms(definition.Id)?.FirstOrDefault(face => face.Index == value
                && ReferenceEquals(face.Definition, definition)) : null;
    }

    /// <summary>The fused-cast choice both faces are cast together under (CR 702.101 fuse).</summary>
    internal const string SplitFuseChoice = "magic.split.fuse";

    private static bool HasLayoutField(CardDefinition definition, string keyword) =>
        definition.OracleText.Split('$').Any(field =>
        {
            var trimmed = field.Trim();
            return trimmed.Equals(keyword, StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith(keyword + " ", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith(keyword + "(", StringComparison.OrdinalIgnoreCase);
        });

    internal bool SplitHasFuse(CardDefinition definition) => HasLayoutField(definition, "Fuse");

    internal bool SplitHasAftermath(CardDefinition definition) => HasLayoutField(definition, "Aftermath");

    /// <summary>The combined definition a fused cast carries: both faces' characteristics, summed cost.</summary>
    internal CardDefinition? FusedDefinition(CardDefinition original)
    {
        var faces = GetSplitFaces(original.Id);
        if (faces is null || !faces.HasFuse || !faces.Matches(original)) return null;
        var combined = CombineSplitDefinition(original, faces);
        return new CardDefinition
        {
            Id = combined.Id, Name = combined.Name, OracleText = combined.OracleText, RulesText = combined.RulesText,
            Types = combined.Types, Keywords = combined.Keywords, Tags = combined.Tags, Stats = combined.Stats,
            Costs = combined.Costs, Abilities = combined.Abilities, ManaValue = combined.ManaValue,
            ManaColors = combined.ManaColors, PrintedManaCost = combined.PrintedManaCost,
            SetCode = combined.SetCode, CollectorNumber = combined.CollectorNumber, Rarity = combined.Rarity,
            RulesVersion = combined.RulesVersion, LocalizedNames = combined.LocalizedNames,
            Extra = new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>(original.Extra)
            {
                [SplitCharacteristicsKey] = faces.Characteristics,
                [SelectedSplitFaceKey] = JsonSerializer.SerializeToElement("fused"),
            }),
        };
    }

    /// <summary>
    /// The fused program: both faces' targets concatenated, each face's plain effects resolving against its
    /// own slice (ModalModeSliceEffect), at the summed cost.
    /// </summary>
    internal MagicSplitSpellAbility? FusedSplitProgram(CardDefinition definition)
    {
        if (GetSplitSpellPrograms(definition.Id) is not { } programs || !SplitHasFuse(definition)) return null;
        var fusedDefinition = FusedDefinition(definition);
        if (fusedDefinition is null) return null;
        var targets = new List<ITargetSpec>();
        var effects = new List<IEffect>();
        var (cardOffset, stackOffset, playerOffset) = (0, 0, 0);
        foreach (var face in programs)
        {
            targets.AddRange(face.Targets);
            var (cards, stacks, players) = ChannelsOf(face.Targets);
            effects.Add(new ModalModeSliceEffect(
                new ActivatedAbility(face.Id, face.Name, face.Costs, face.Targets, face.Effects, face.Text),
                face.Effects, cardOffset, cards, stackOffset, stacks, playerOffset, players));
            cardOffset += cards; stackOffset += stacks; playerOffset += players;
        }
        if (programs.Any(face => face.Costs is not [MagicManaCost])) return null;
        var cost = programs[0].Costs.OfType<MagicManaCost>().Single().Cost;
        var other = programs[1].Costs.OfType<MagicManaCost>().Single().Cost;
        var summed = new MagicMana.ManaCost(cost.Value + other.Value, [.. cost.Colors, .. other.Colors]);
        var text = string.Join(" ", programs.Select(face => face.Text));
        var temp = new ActivatedAbility(definition.Id + ":face:0+1", $"Cast {definition.Name}",
            [new MagicManaCost(summed)], targets, effects, text);
        return new MagicSplitSpellAbility(fusedDefinition, 0, temp, "0+1");
    }

    private static (int Cards, int Stacks, int Players) ChannelsOf(IReadOnlyList<ITargetSpec> specs)
    {
        var (cards, stacks, players) = (0, 0, 0);
        foreach (var spec in specs)
            if (spec is PlayerTargetSpec) players++;
            else if (spec is StackTargetSpec) stacks++;
            else cards++;
        return (cards, stacks, players);
    }
}

/// <summary>Marks a spell cast as an aftermath face from the graveyard: exiled instead of the graveyard as it leaves the stack.</summary>
internal static class AftermathCast
{
    internal const string Tag = "magic.aftermath-cast";
}
