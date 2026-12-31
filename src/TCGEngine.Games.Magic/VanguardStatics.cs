// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The static abilities of the implemented vanguard cards (CR 902.7: they function from the command zone), as the
/// group programs <see cref="StaticCreatureGrants"/> applies to creatures: power and toughness in layer 7c, keywords in
/// layer 6, read from the board whenever they are asked, so nothing is stamped on a creature.
/// </summary>
/// <remarks>
/// <para>
/// <b>One entry per printed sentence.</b> A sentence the module's own group-static reader reads
/// (<see cref="StaticCreatureGrants.Read"/>: "Creatures you control get +1/+0.", "... have vigilance.") is taken from
/// that reader, so an avatar and a permanent printing the same words run the same program. A sentence it does not
/// read is written here by hand, next to the sentence it implements; <c>VanguardAvatarStaticsTests</c> proves each
/// one on the board.
/// </para>
/// <para>
/// <b>"You" is the avatar's owner</b>, who controls it for the whole game (CR 902.6), so a program's
/// <see cref="StaticCreatureGrants.Scope.Controller"/> means the vanguard's player.
/// </para>
/// </remarks>
internal static class VanguardStatics
{
    /// <summary>A printed static sentence and the programs that implement it.</summary>
    internal sealed record StaticLine(string Text, IReadOnlyList<StaticCreatureGrants.Program> Programs, int AdditionalBlocks = 0);

    internal const string TwoHeadedGiantBlocks = "Each creature you control can block an additional creature each combat.";

    private static bool Creature(MatchState state, CardInstanceId id) => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);

    /// <summary>
    /// CR 301.5a: the creature an Equipment is attached to is the "equipped creature" - an Equipment as the module's
    /// equip rules know it (<see cref="EquipmentAttachment.IsEquipment"/>).
    /// </summary>
    private static bool Equipped(MatchState state, CardInstanceId id) =>
        state.Battlefields.Any(attachment => attachment.AttachedTo == id && EquipmentAttachment.IsEquipment(state.Cards.GetDefinition(attachment.Id)));

    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyList<StaticLine>>> Lines = new(Build);

    /// <summary>The static sentences of an implemented avatar with their programs (empty when it prints none).</summary>
    internal static IReadOnlyList<StaticLine> LinesOf(string name) =>
        Lines.Value.TryGetValue(name, out var lines) ? lines : [];

    private static IReadOnlyDictionary<string, IReadOnlyList<StaticLine>> Build()
    {
        var lines = new Dictionary<string, IReadOnlyList<StaticLine>>(StringComparer.Ordinal);
        // The module's reader, verbatim: a sentence it does not read is a construction error, not a silent gap.
        StaticLine Read(string text) => new(text, [StaticCreatureGrants.Read(text)
            ?? throw new InvalidOperationException($"The static sentence '{text}' is not read by the group-static reader.")]);

        lines[VanguardImplementation.Ertai] =
            [Read("Creatures you control have hexproof. (They can't be the targets of spells or abilities your opponents control.)")];
        lines[VanguardImplementation.GoblinWarchief] = [Read("Attacking creatures you control get +1/+0.")];
        lines[VanguardImplementation.Maraxus] = [Read("Creatures you control get +1/+0.")];
        lines[VanguardImplementation.OniOfWildPlaces] = [Read("Creatures you control have haste.")];
        lines[VanguardImplementation.Orim] = [Read("Creatures you control have reach.")];
        lines[VanguardImplementation.Selenia] = [Read("Creatures you control have vigilance.")];
        lines[VanguardImplementation.Serra] = [Read("Creatures you control get +0/+2.")];
        lines[VanguardImplementation.Tahngarth] = [Read("Creatures you control have haste.")];

        // CR 702.28b: shadow is not in the group reader's keyword list; the evasion rule itself is
        // (MagicRules.Evasion: a creature with shadow blocks and is blocked only by creatures with shadow).
        const string shadow = "Creatures you control have shadow. (They can block and be blocked only by creatures with shadow.)";
        lines[VanguardImplementation.Lyna] =
        [
            new(shadow, [new StaticCreatureGrants.Program(shadow, false, StaticCreatureGrants.Scope.Controller, Creature, 0, 0,
                [MagicKeywords.Shadow])]),
        ];

        // CR 509.1a: a creature that "can block an additional creature" may block one more attacker (AdditionalBlocks).
        lines[VanguardImplementation.TwoHeadedGiant] =
        [
            Read("Creatures you control have menace. (They can't be blocked except by two or more creatures.)"),
            new(TwoHeadedGiantBlocks, [], AdditionalBlocks: 1),
        ];

        // "Equipped creatures you control": creatures you control with an Equipment attached (CR 301.5a).
        const string equipped = "Equipped creatures you control get +1/+0 and have first strike.";
        lines[VanguardImplementation.RakshaGoldenCub] =
        [
            Read("Creatures you control get +0/+1."),
            new(equipped, [new StaticCreatureGrants.Program(equipped, false, StaticCreatureGrants.Scope.Controller,
                (state, id) => Creature(state, id) && Equipped(state, id), 1, 0, [MagicKeywords.FirstStrike])]),
        ];

        // CR 107.3 / 611.3a: X is counted whenever the creatures' power is asked, from the avatar owner's hand.
        const string multani = "Creatures you control get +X/+0, where X is the number of cards in your hand.";
        lines[VanguardImplementation.Multani] =
        [
            new(multani, [new StaticCreatureGrants.Program(multani, false, StaticCreatureGrants.Scope.Controller, Creature, 1, 0, [])
            {
                Times = (state, source) => state.Zone(ZoneId.Of(ZoneKind.Hand, source.Controller)).Order.Count,
            }]),
        ];

        // "for each of its colors": one +1/+1 per color the creature has (CR 105.2, 202.2) - the five colors are the
        // only colors (CR 105.1), so one program per color, each applying to the creatures that have it, sums exactly
        // to the creature's number of colors.
        const string reaper = "Each creature you control gets +1/+1 for each of its colors.";
        lines[VanguardImplementation.ReaperKing] =
        [
            new(reaper, new[] { "W", "U", "B", "R", "G" }.Select(color => new StaticCreatureGrants.Program(reaper, false,
                StaticCreatureGrants.Scope.Controller, (state, id) => Creature(state, id) && MagicRules.HasCurrentColor(state, id, color),
                1, 1, [])).ToArray()),
        ];
        return lines;
    }

    /// <summary>
    /// The face-up vanguard cards in their owners' command zones with their static programs - the sources
    /// <see cref="StaticCreatureGrants"/> adds to the battlefield's (CR 902.7, 113.6p). Nothing in a game without one.
    /// </summary>
    internal static IEnumerable<(CardInstance Source, IReadOnlyList<StaticCreatureGrants.Program> Programs)> Sources(MatchState state)
    {
        foreach (var avatar in VanguardAvatars.InCommandZones(state))
        {
            var programs = LinesOf(state.Cards.GetDefinition(avatar.Id).Name).SelectMany(line => line.Programs).ToArray();
            if (programs.Length > 0) yield return (avatar, programs);
        }
    }

    /// <summary>How many more attackers this blocker may block because of its controller's vanguard (CR 509.1a).</summary>
    internal static int AdditionalBlocks(MatchState state, CardInstance blocker)
    {
        if (blocker.Zone.Kind != ZoneKind.Battlefield) return 0;
        var extra = 0;
        foreach (var avatar in VanguardAvatars.InCommandZones(state))
        {
            if (avatar.Controller != blocker.Controller) continue;
            foreach (var line in LinesOf(state.Cards.GetDefinition(avatar.Id).Name))
                if (line.AdditionalBlocks > 0 && Creature(state, blocker.Id)) extra += line.AdditionalBlocks;
        }
        return extra;
    }
}
