// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The instructions a resolving spell or ability really runs when its registered program holds a number stand-in: an X spell
/// (<see cref="AnnouncedXProgramEffect"/>), an {X} activation (<see cref="AnnouncedXActivationEffect"/>) or a counted
/// instruction ("where X is the number of lands you control", <see cref="CountedProgramEffect"/>).
/// </summary>
/// <remarks>
/// A stand-in reads the program for its number. When it ran that program itself, an instruction in it that asks a question
/// (a library search, the order of milled cards) found the entry gone from the stack, and every answer was refused. The
/// resolution therefore runs the program in place of the stand-in, and every binding of an answer reads it here, whatever
/// instructions a number reads into: X = 10 milled cards and X = 4 milled cards are different instructions. The number is fixed
/// once (CR 601.2b, 602.2b for an announced X; CR 608.2h for a counted one, counted as the instruction starts and recorded in
/// the resolution's choices as <c>counted:&lt;index&gt;:&lt;n&gt;</c>), so the answer reads the program that asked.
/// </remarks>
internal static class AnnouncedXProgram
{
    private const string CountedPrefix = "counted:";

    /// <summary>The program of <paramref name="resolution"/>, every number stand-in replaced by the program for its number.</summary>
    internal static IReadOnlyList<IEffect> Of(AbilityResolution resolution)
    {
        var registered = resolution.Ability.Effects;
        if (!registered.Any(IsStandIn)) return registered;
        var program = new List<IEffect>();
        for (var index = 0; index < registered.Count; index++)
            program.AddRange(ProgramAt(resolution, registered[index], index) ?? [registered[index]]);
        return program;
    }

    /// <summary>
    /// <paramref name="effects"/> with each stand-in of the resolving <paramref name="context"/> replaced by its program; a counted
    /// number is counted now and recorded.
    /// </summary>
    internal static IEnumerable<IEffect> Expand(IEnumerable<IEffect> effects, EffectContext context)
    {
        var registered = context.Resolution.Ability.Effects;
        foreach (var effect in effects)
        {
            // A spell's program may arrive as a fresh copy of its registered instructions; the one with the same id counts.
            var index = IsStandIn(effect) ? IndexOf(registered, effect) : -1;
            if (index >= 0) Fix(context, registered[index], index);
            if (index >= 0 && ProgramAt(context.Resolution, registered[index], index) is { } program)
            {
                foreach (var instruction in program) yield return instruction;
                continue;
            }
            yield return effect;
        }
    }

    private static bool IsStandIn(IEffect effect) => effect is AnnouncedXActivationEffect or AnnouncedXProgramEffect or CountedProgramEffect;

    private static int IndexOf(IReadOnlyList<IEffect> registered, IEffect effect)
    {
        for (var index = 0; index < registered.Count; index++)
            if (registered[index].GetType() == effect.GetType() && registered[index].Id == effect.Id) return index;
        return -1;
    }

    private static IReadOnlyList<IEffect>? ProgramAt(AbilityResolution resolution, IEffect effect, int index)
    {
        var program = effect switch
        {
            AnnouncedXActivationEffect activation when XCostActivation.TryRead(resolution.ChosenModes, out var x) && (x > 0 || activation.AllowsZero) => activation.ProgramFor(x),
            AnnouncedXProgramEffect spell when Announced(resolution.ChosenModes, out var x) || Counted(resolution, index, out x)
                => AnnouncedXSpell.ProgramFor(spell.Definition, x)?.Effects,
            CountedProgramEffect counted when Counted(resolution, index, out var n) && n > 0 => counted.ProgramFor(n),
            _ => null,
        };
        return program is { Count: > 0 } ? program : null;
    }

    private static void Fix(EffectContext context, IEffect effect, int index)
    {
        // A count is taken when its instruction is performed (CR 608.2h); the program is read before any of it runs, so only a
        // count that leads its program is taken here. A later one keeps counting for itself when its turn comes.
        if (index != 0 || Counted(context.Resolution, index, out _)) return;
        int? number = effect switch
        {
            AnnouncedXProgramEffect spell when !Announced(context.Resolution.ChosenModes, out _)
                && AnnouncedXSpell.CountedValue(spell.Definition) is { } count => Math.Max(0, count(context)),
            // "defending player" counted per attacker in an attack on several players runs its own program (CR 802.2a).
            CountedProgramEffect counted when !PerAttackerCount.Applies(counted, context) => counted.CountNow(context),
            _ => null,
        };
        if (number is { } n)
            context.Resolution.AnnounceChosenMode(CountedPrefix + index.ToString(CultureInfo.InvariantCulture) + ":" + n.ToString(CultureInfo.InvariantCulture));
    }

    private static bool Counted(AbilityResolution resolution, int index, out int number)
    {
        number = 0;
        var key = CountedPrefix + index.ToString(CultureInfo.InvariantCulture) + ":";
        return resolution.ChosenModes.FirstOrDefault(mode => mode.StartsWith(key, StringComparison.Ordinal)) is { } chosen
            && int.TryParse(chosen.AsSpan(key.Length), NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    private static bool Announced(IReadOnlyList<string> modes, out int x) =>
        XValue.TryRead(modes, out x) || XCostActivation.TryRead(modes, out x);
}
