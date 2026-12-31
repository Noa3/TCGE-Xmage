// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Finds the instruction a waiting question belongs to, also inside "if you do, ...", and what is still to be done after it.
/// </summary>
/// <remarks>
/// A program stops at a question and continues from there when it is answered. An instruction may stand anywhere: before others
/// ("Surveil 2, then draw two cards."), behind a condition, or inside an optional instruction ("You may sacrifice a land. If you
/// do, search your library ..."). Looking only at the first or last instruction refused the answer or forgot the rest.
/// </remarks>
internal static class NestedProgram
{
    /// <summary>What <paramref name="effect"/> performs itself, one program for each way it can go.</summary>
    private static IEnumerable<IReadOnlyList<IEffect>> Branches(IEffect effect) => effect switch
    {
        OptionalTriggerEffect optional => [optional.Inner],
        OptionalPaymentEffect payment => [payment.Inner],
        SacrificeOwnPermanentEffect sacrifice => [sacrifice.Then],
        MayDiscardThenEffect discard => [discard.Then],
        ScryChoiceEffect scry => [scry.Then],
        EitherOrEffect either => [either.First, either.Second],
        PayEnergyThenEffect energy => [energy.Inner],
        PayLifeThenEffect life => [life.Inner],
        CompositeEffect composite => [composite.Effects],
        _ => [],
    };

    /// <summary>Every instruction of the program in reading order, the ones inside others after them.</summary>
    internal static IEnumerable<IEffect> All(IEnumerable<IEffect> program) =>
        program.SelectMany(effect => Branches(effect).SelectMany(All).Prepend(effect));

    /// <summary>The first instruction of type <typeparamref name="T"/> in reading order.</summary>
    internal static T? Find<T>(IEnumerable<IEffect> program) where T : class, IEffect => All(program).OfType<T>().FirstOrDefault();

    /// <summary>
    /// What follows <paramref name="answered"/>. Empty when the program holds the same instruction twice: which one was answered
    /// is not recorded, and asking the same question without end would be worse than ending there.
    /// </summary>
    internal static IReadOnlyList<IEffect> After(IReadOnlyList<IEffect> program, IEffect answered) =>
        All(program).Count(effect => effect.GetType() == answered.GetType() && effect.Id == answered.Id) == 1
            ? Rest(program, answered) ?? [] : [];

    private static IReadOnlyList<IEffect>? Rest(IReadOnlyList<IEffect> program, IEffect answered)
    {
        for (var index = 0; index < program.Count; index++)
        {
            if (ReferenceEquals(program[index], answered)) return program.Skip(index + 1).ToArray();
            foreach (var branch in Branches(program[index]))
                if (Rest(branch, answered) is { } nested) return [.. nested, .. program.Skip(index + 1)];
        }
        return null;
    }
}
