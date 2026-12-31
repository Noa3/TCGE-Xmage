// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string ResolvingSplitFace = "magic.split.resolving:";

    private ActionResult BindSplitCast(CardDefinition original, IReadOnlyList<string> choices,
        out CardDefinition definition, out MagicSplitSpellAbility? face)
    {
        definition = original;
        face = null;
        // CR 702.37c / 708.2a: a card cast face down is a 2/2 creature spell with no other characteristics.
        if (Morph.IsChosen(choices))
        {
            if (Morph.CostOf(original) is null)
                return ActionResult.Rejected("This card has no supported morph cost.");
            definition = Morph.FaceDown(original);
            return ActionResult.AcceptedResult;
        }
        // CR 702.146a / 712.11: a card cast transformed for its disturb cost has only its back face's characteristics.
        if (Disturb.IsChosen(choices))
        {
            var front = _pool.FrontFaceOf(original) ?? original;
            if (Disturb.CostOf(front) is null || _pool.PlayableTransformBackOf(front) is not { } transformed)
                return ActionResult.Rejected("This card has no supported disturb back face.");
            definition = transformed;
            return ActionResult.AcceptedResult;
        }
        // CR 712.12: a modal double-faced card played as its back face has only the back face's characteristics.
        if (ModalDoubleFaced.IsBackChosen(choices))
        {
            if (_pool.PlayableLandBackOf(original) is not { } back)
                return ActionResult.Rejected("This card has no supported land back face.");
            definition = back;
            return ActionResult.AcceptedResult;
        }
        // CR 715.3: an Adventurer card cast as its Adventure has only the Adventure's characteristics and program.
        if (Adventure.IsChosen(choices))
        {
            if (_pool.AdventureOf(original) is not { } adventure)
                return ActionResult.Rejected("This card has no supported Adventure.");
            definition = adventure.Face;
            return ActionResult.AcceptedResult;
        }
        if (!original.Name.Contains(" // ", StringComparison.Ordinal))
        {
            // CR 601.2b/700.2b: a modal spell's modes are announced before targets and payment; several modes resolve
            // in printed order through one combined program.
            if (_pool.ModalSpellModes(original) is not { } modes) return ActionResult.AcceptedResult;
            if (ModalSpells.ChoiceIndices(choices) is not { } indices || ModalSpells.SpecOf(original) is not { } spec
                || !spec.Allows(indices) || indices.Any(index => index < 0 || index >= modes.Count))
                return ActionResult.Rejected("Choose the printed number of modes of this spell before payment.");
            // Entwine (CR 702.42): exceeding the printed number needs the entwine announcement
            // and every mode; announcing entwine without all modes is not a legal choice.
            if (spec.EntwineCost is not null
                && ((indices.Length > spec.EffectiveBaseMax
                        && !(choices.Contains(ModalSpells.EntwineChoice) && indices.Length == modes.Count))
                    || (choices.Contains(ModalSpells.EntwineChoice) && indices.Length != modes.Count)))
                return ActionResult.Rejected("Entwine chooses every mode: pay the entwine cost and choose all modes, or choose the printed number.");
            var sorted = indices.OrderBy(index => index).ToArray();
            if (sorted.Length == 1)
            {
                definition = modes[sorted[0]].Definition;
                return ActionResult.AcceptedResult;
            }
            if (_pool.CombinedModalProgram(original, sorted) is not { } combined)
                return ActionResult.Rejected("This modal spell's chosen modes have no complete combined program.");
            definition = combined.Definition;
            return ActionResult.AcceptedResult;
        }
        var programs = _pool.GetSplitSpellPrograms(original.Id);
        if (programs is null) return ActionResult.Rejected("This split card's complete programs are not supported.");
        // CR 702.101 fuse: both faces together for their combined cost.
        if (choices is [MagicCardPool.SplitFuseChoice] && _pool.FusedDefinition(original) is { } fusedDefinition)
        {
            definition = fusedDefinition;
            return ActionResult.AcceptedResult;
        }
        if (choices.Count != 1 || (face = programs.FirstOrDefault(program => program.Choice == choices[0])) is null)
            return ActionResult.Rejected("Choose exactly one printed split-card face before payment.");
        definition = face.Definition;
        return ActionResult.AcceptedResult;
    }

    /// <summary>Real selected-face rule characteristics; never infer these from a display description.</summary>
    public static MagicSpellFace? CurrentSplitFace(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Stack } card
            || !state.Cards.GetDefinition(id).Extra.TryGetValue(MagicCardPool.SplitCharacteristicsKey, out var faces)
            || faces.ValueKind != JsonValueKind.Array || faces.GetArrayLength() != 2) return null;
        var stack = state.Stack.FirstOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == id);
        int index;
        if (stack is not null)
        {
            if (stack.Resolution.Ability is not MagicSplitSpellAbility program
                || stack.Resolution.ChosenModes.Count != 1 || stack.Resolution.ChosenModes[0] != program.Choice) return null;
            index = program.Index;
        }
        else if (card.Tags.Contains(ResolvingSplitFace + "0")) index = 0;
        else if (card.Tags.Contains(ResolvingSplitFace + "1")) index = 1;
        else return null;
        var face = faces[index];
        return new MagicSpellFace(face.GetProperty("Name").GetString()!, face.GetProperty("PrintedManaCost").GetString()!,
            face.GetProperty("Types").EnumerateArray().Select(type => type.GetString()!),
            face.GetProperty("OracleText").GetString()!);
    }

    // Core pops an entry before running its synchronous effects. Keep the same authoritative face
    // available to current-characteristic consumers for that call only; no extra saved face state.
    private static IDisposable? EnterSplitResolution(MatchState state, StackEntry entry) =>
        entry.Resolution.Ability is MagicSplitSpellAbility face && state.Cards.TryGet(entry.SourceCard) is { } card
            ? new SplitResolutionScope(card, face.Index) : null;

    private sealed class SplitResolutionScope : IDisposable
    {
        private readonly CardInstance _card;
        public SplitResolutionScope(CardInstance card, int index)
        {
            _card = card;
            card.Tags.Remove(ResolvingSplitFace + "0");
            card.Tags.Remove(ResolvingSplitFace + "1");
            card.Tags.Add(ResolvingSplitFace + index);
        }
        public void Dispose()
        {
            _card.Tags.Remove(ResolvingSplitFace + "0");
            _card.Tags.Remove(ResolvingSplitFace + "1");
        }
    }

    /// <summary>What a cast of the card announces and targets: one program, or one for each legal choice of modes.</summary>
    private IEnumerable<(IReadOnlyList<string> Modes, IReadOnlyList<ITargetSpec> Targets, string Label)> CastPrograms(CardDefinition card)
    {
        if (_pool.ModalSpellModes(card) is not { } modes) return [([], _pool.GetTargetSpecs(card), string.Empty)];
        return ModalSpells.Combinations(modes.Count, ModalSpells.SpecOf(card) ?? new ModalSpells.ModalSpec(1, 1, false))
            .Select(indices => (Indices: indices, Program: indices.Length == 1 ? modes[indices[0]] : _pool.CombinedModalProgram(card, indices)))
            .Where(choice => choice.Program is not null)
            .Select(choice => ((IReadOnlyList<string>)choice.Indices.Select(index => modes[index].Choice).ToArray(),
                choice.Program!.Ability.Targets, choice.Program.Label));
    }

    private IEnumerable<LegalAction> GetModalCastActions(MatchState state, PlayerId player, CardInstanceId id,
        CardDefinition card, IReadOnlyList<ModalSpellMode> modes)
    {
        var spec = ModalSpells.SpecOf(card) ?? new ModalSpells.ModalSpec(1, 1, false);
        foreach (var indices in ModalSpells.Combinations(modes.Count, spec))
        {
            var combined = indices.Length == 1 ? modes[indices[0]] : _pool.CombinedModalProgram(card, indices);
            if (combined is null) continue;
            // Several one-object targets: one offer for the combination, the targets asked afterwards (AskTargets).
            if (AskTargets.Applies(combined.Ability.Targets) && spec.EntwineCost is null && Teamwork.PowerOf(card) is null)
            {
                foreach (var asked in AskedTargetOffer(state, player, id, card, combined, indices.Select(index => modes[index].Choice).ToArray()))
                    yield return asked;
                continue;
            }
            foreach (var targets in EnumerateTargetCombinations(state, combined.Ability.Targets, Teams, id,
                card.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()))
            {
                // Entwine: choosing every mode announces the entwine cost beside the modes.
                var isEntwined = spec.EntwineCost is not null && indices.Length == modes.Count && indices.Length > spec.EffectiveBaseMax;
                var play = new PlayCardAction {
                    Player = player, Card = id, ChosenModes = isEntwined
                        ? [.. indices.Select(index => modes[index].Choice), ModalSpells.EntwineChoice]
                        : indices.Select(index => modes[index].Choice).ToArray(),
                    Targets = targets.Cards, StackTargets = targets.Stack, PlayerTargets = targets.Players
                };
                if (Validate(state, play).Accepted)
                    yield return new LegalAction(play, $"{card.Name}: {combined.Label}", card.Name);
                // Teamwork variant of the same combination: the tap announced beside the modes
                // (a teamwork choose-both head needs it to exceed the printed number).
                if (Teamwork.PowerOf(card) is { } needed && Teamwork.ChosenSet(state, player, needed) is { } tapSet)
                {
                    var teamworkPlay = play with
                    {
                        ChosenModes = [.. play.ChosenModes, Teamwork.Choice],
                        ChosenCostCards = tapSet,
                    };
                    if (Validate(state, teamworkPlay).Accepted)
                        yield return new LegalAction(teamworkPlay, $"{card.Name}: {combined.Label} (teamwork)", card.Name);
                }
            }
        }
    }

    private IEnumerable<LegalAction> GetSplitCastActions(MatchState state, PlayerId player, CardInstanceId id,
        IReadOnlyList<MagicSplitSpellAbility> faces)
    {
        foreach (var face in faces)
        foreach (var targets in EnumerateTargetCombinations(state, face.Targets, Teams, id,
            face.Definition.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()))
        {
            var play = new PlayCardAction {
                Player = player, Card = id, ChosenModes = new[] { face.Choice },
                Targets = targets.Cards, StackTargets = targets.Stack, PlayerTargets = targets.Players
            };
            if (Validate(state, play).Accepted)
                yield return new LegalAction(play, "Play " + face.Definition.Name, face.Definition.Name);
        }
        // Fuse: both faces together at their combined cost (CR 702.101).
        if (_pool.Find(faces[0].Definition.Id) is { } combined && _pool.FusedSplitProgram(combined) is { } fused)
        foreach (var targets in EnumerateTargetCombinations(state, fused.Targets, Teams, id,
            combined.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()))
        {
            var play = new PlayCardAction {
                Player = player, Card = id, ChosenModes = new[] { MagicCardPool.SplitFuseChoice },
                Targets = targets.Cards, StackTargets = targets.Stack, PlayerTargets = targets.Players
            };
            if (Validate(state, play).Accepted)
                yield return new LegalAction(play, "Fuse " + combined.Name, combined.Name);
        }
    }

    // Aftermath (CR 702.147): the second face cast from its owner's graveyard.
    private IEnumerable<LegalAction> GetAftermathActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.ToArray())
        {
            var definition = state.Cards.GetDefinition(id);
            if (!_pool.SplitHasAftermath(definition) || _pool.GetSplitSpellPrograms(definition.Id) is not { } faces) continue;
            var face = faces[1];
            foreach (var targets in EnumerateTargetCombinations(state, face.Targets, Teams, id,
                face.Definition.ManaColors.Select(MagicKeywords.ProtectionColors.SymbolToName).ToArray()))
            {
                var play = new PlayCardAction {
                    Player = player, Card = id, ChosenModes = new[] { face.Choice },
                    Targets = targets.Cards, StackTargets = targets.Stack, PlayerTargets = targets.Players
                };
                if (Validate(state, play).Accepted)
                    yield return new LegalAction(play, "Aftermath " + face.Definition.Name, face.Definition.Name);
            }
        }
    }
}
