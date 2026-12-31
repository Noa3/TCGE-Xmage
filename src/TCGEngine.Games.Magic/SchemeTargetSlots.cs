// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// One instance of the word "target" in a scheme's triggered ability (CR 115.1d): the printed phrase, how many objects or
/// players it may name at most, and which. Every such word the implemented schemes print is "up to", so a slot may stay empty.
/// </summary>
/// <param name="Text">The printed target phrase, quoted from the Oracle text (shown as the option group).</param>
/// <param name="Max">How many different objects the word may name ("up to three target ...": 3; "any number": int.MaxValue).</param>
/// <param name="Card">The permanents it may name, or null for a player word.</param>
/// <param name="Player">The players it may name, or null for a permanent word.</param>
internal sealed record SchemeTargetSlot(string Text, int Max, Func<MatchState, CardInstanceId, bool>? Card = null,
    PlayerTargetSpec? Player = null);

/// <summary>
/// The target words of a scheme ability that prints several of them or "up to N" (Tooth, Claw, and Tail; All Shall Smolder in
/// My Wake; Into the Earthen Maw). They are chosen in one question as the ability is put on the stack (CR 603.3d, 601.2c):
/// an object at most once per word, but the same object may be named by different words (CR 115.3), and every word may stay
/// empty. Each chosen card is in the resolution's targets, so ward and "becomes the target" abilities see it.
/// </summary>
/// <remarks>
/// A modal scheme ability ("choose one —", CR 700.2) uses the same question for its mode, which is likewise chosen as the ability
/// is put on the stack (CR 700.2b, 601.2b): <see cref="Modes"/> holds the printed modes and the ability has no target word.
/// </remarks>
internal sealed class SchemeTargetSlots(IReadOnlyList<SchemeTargetSlot> slots, IReadOnlyList<string>? modes = null) : ITargetSpec
{
    internal IReadOnlyList<SchemeTargetSlot> Slots { get; } = slots;

    /// <summary>The printed modes of a modal ability, without their bullets; empty for an ability with target words.</summary>
    internal IReadOnlyList<string> Modes { get; } = modes ?? [];

    internal static SchemeTargetSlots ForModes(IReadOnlyList<string> modes) => new([], modes);

    /// <summary>The most targets the ability can have ("any number" is <see cref="int.MaxValue"/>).</summary>
    internal int Capacity => (int)Math.Min(int.MaxValue, Slots.Sum(slot => (long)slot.Max));

    public string Describe() => string.Join(", ", Slots.Select(slot => slot.Text));

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        state.Battlefields.Where(card => Slots.Any(slot => slot.Card?.Invoke(state, card.Id) == true))
            .Select(card => card.Id).ToArray();
}
