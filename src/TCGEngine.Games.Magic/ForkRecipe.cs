// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Copy target instant or sorcery spell, except that the copy is red. You may choose new
/// targets for the copy." (Fork, every printing): the copy is a new spell on the stack
/// (CR 707.10) with the original's choices and targets (keeping them is the permitted
/// "may choose new targets" choice), except its color is red instead of the original's
/// (<see cref="RedCopyMode"/>, read by MagicRules.StackSpellHasColor). The Alpha printing
/// copying the bounded Channel program keeps its exact slice (CopyChannelSpell).
/// </summary>
internal static class ForkRecipe
{
    private const string Name = "Fork";
    private const string Edition = "Limited Edition Alpha";
    internal const string Printing = "fork|limited-edition-alpha";
    internal const string SpellId = Printing + ":spell";
    internal const string Text = "Copy target instant or sorcery spell, except that the copy is red. You may choose new targets for the copy.";
    internal const string RedCopyMode = "magic.fork.red-copy";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Red, MagicColors.Red]);
    private static readonly StackTargetSpec Target = new("target instant or sorcery spell", (state, entry) =>
        entry is { Kind: StackItemKind.Spell, Countered: false } && (MagicRules.IsCopiedChannel(entry)
            || state.Cards.TryGet(entry.SourceCard) is { DefinitionId: ChannelRecipe.Printing, Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
                && ChannelRecipe.IsProgram(entry.Resolution.Ability)
            || MagicRules.IsForkLegalCopyTarget(state, entry)));

    internal static bool IsAlphaCandidate(CardDefinition card) => card.Name == Name && card.SetCode == Edition;

    internal static bool IsCandidate(CardDefinition card) => card.Name == Name && card.OracleText == Text;

    private static bool Matches(CardDefinition card) => IsCandidate(card)
        && card.PrintedManaCost == "{R}{R}"
        && card.RulesText == Text && card.Types is [MagicCardTypes.Instant]
        && card.ManaValue == 0 && card.ManaColors is ["Red", "Red"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.Keywords.Count == 0 && card.Abilities.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card) && (cost is not { } actual || MatchesPrice(actual))
            ? new($"{card.Id}:spell", Name, [new MagicManaCost(Price)], [Target], [new CopyInstruction()], Text)
            : null;

    internal static bool HasBoundProgram(MagicCardPool pool) => pool.Find(Printing) is { } definition && Matches(definition)
        && pool.HasSpell(Printing) && IsProgram(pool.AsSpellAbility(definition));

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility { Text: Text,
        Targets: [var target], Costs: [MagicManaCost cost], Effects: [CopyInstruction] }
        && ReferenceEquals(target, Target) && MatchesPrice(cost.Cost);

    private static bool MatchesPrice(MagicMana.ManaCost cost) => cost.Value == 0 && cost.Colors.SequenceEqual(Price.Colors);

    internal sealed class CopyInstruction : EffectComponent
    {
        public override string Id => "fork:copy-spell-red";
        public override string Describe() => "copy target instant or sorcery spell as a red spell";
        public override void Resolve(EffectContext context) =>
            throw new InvalidOperationException("Fork must resolve through the Magic stack.");
    }
}
