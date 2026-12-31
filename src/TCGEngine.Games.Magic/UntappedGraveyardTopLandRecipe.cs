// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class UntappedGraveyardTopLandRecipe
{
    private const string Sanctuary = "Mystic Sanctuary";
    private const string Cottage = "Witch's Cottage";
    private const string TriggerSuffix = ":entry_graveyard_library_top";
    private sealed record Program(string Name, string Set, string Number, string Type, MagicColors Color,
        string Subject, TargetSpec Target, bool Modern = false)
    {
        public string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        public string Mana => $"{{T}}: Add {{{Color.Letter()}}}.";
        public string Entry => $"{(Modern ? "This land enters" : Name + " enters the battlefield")} tapped unless you control three or more other {Type}s.";
        public string Trigger => $"When {(Modern ? "this land enters" : Name + " enters the battlefield")} untapped, you may put target {Subject} from your graveyard on top of your library.";
    }

    private static TargetSpec OwnGraveyardTarget(string subject, Func<CardDefinition, bool> accepts) => new(
        $"target {subject} in your graveyard", (state, chooser, id) => MagicTargets.CardInOwnGraveyard.IsLegalTarget(state, id, chooser)
            && accepts(state.Cards.GetDefinition(id)));

    private static readonly TargetSpec SpellCard = OwnGraveyardTarget("instant or sorcery card",
        definition => definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery));
    private static readonly TargetSpec CreatureCard = OwnGraveyardTarget("creature card", definition => definition.HasType(MagicCardTypes.Creature));
    private static readonly Program[] Programs =
    [
        new(Sanctuary, "Throne of Eldraine", "247", MagicBasicLands.Island, MagicColors.Blue, "instant or sorcery card", SpellCard),
        new(Sanctuary, "Secrets of Strixhaven Commander", "388", MagicBasicLands.Island, MagicColors.Blue, "instant or sorcery card", SpellCard, Modern: true),
        new(Cottage, "Throne of Eldraine", "249", MagicBasicLands.Swamp, MagicColors.Black, "creature card", CreatureCard),
    ];
    private static readonly OptionalGraveyardLibraryTopEffect Optional = new();

    internal static bool Knows(string name) => name is Sanctuary or Cottage;

    private static Program? ReadProgram(string name, string id, string set, string number, IReadOnlyList<string> types, string oracle) =>
        Programs.FirstOrDefault(program => program.Name == name && program.Id == id && program.Set == set && program.Number == number
            && types is [MagicCardTypes.Land, var subtype] && subtype == program.Type
            && oracle == $"({program.Mana})${program.Entry}${program.Trigger}");

    internal static OracleInterpreter.Result Read(XmageCard card) => card.ManaCost.Length == 0 && card.Power.Length == 0
        && card.Toughness.Length == 0 && card.Loyalty is null
        && ReadProgram(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.OracleText) is { } program
        ? new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [], [new AddManaEffect(program.Color)], program.Mana, isManaAbility: true),
            new TriggeredAbility(card.Id + TriggerSuffix, card.Name, TriggerType.OnEnterBattlefield, [], [program.Target], [Optional], program.Trigger),
        ], [], [])
        : new([], [card.OracleText], []);

    private static Program? ReadProgram(CardDefinition card) => Knows(card.Name) && card.PrintedManaCost == string.Empty && card.ManaValue == 0
        && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.OracleText == card.RulesText
        ? ReadProgram(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.OracleText) : null;

    internal static string? SourceDefinitionId(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Conditions.Count: 0,
            Costs.Count: 0, Targets: [var target], Effects: [var effect] } && ReferenceEquals(effect, Optional)
        ? Programs.FirstOrDefault(program => ability.Id == program.Id + TriggerSuffix && ability.Name == program.Name
            && ability.Text == program.Trigger && ReferenceEquals(target, program.Target))?.Id : null;

    internal static bool IsTrigger(TriggeredAbility ability) => SourceDefinitionId(ability) is not null;
    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => ReadProgram(card) is not null && SourceDefinitionId(ability) == card.Id;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => ReadProgram(card) is { } program
        && pool.GetAbilities(card) is [ActivatedAbility mana, TriggeredAbility trigger] && SourceDefinitionId(trigger) == card.Id
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && mana.Id == card.Id + ":tap_mana" && mana.Text == program.Mana
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Amount: 1 } add] } && add.Color == program.Color;

    internal static bool EntersTapped(MatchState state, CardInstance entering, CardDefinition card) =>
        ReadProgram(card) is { } program && MagicRules.CountCurrentLands(state, entering.Controller, program.Type) < 3;
}

internal sealed class OptionalGraveyardLibraryTopEffect : OptionalTargetedEntryEffect
{
    internal const string CommanderOption = "command-zone";
    internal const string CommanderLabel = "Put into command zone instead";
    internal const string Prompt = "Put the targeted card on top of your library?";
    internal const string AcceptLabel = "Put it on top of your library.";
    internal const string DeclineLabel = "Leave it in the graveyard.";
    public override string Id => "optional_entry_graveyard_library_top";
    public override string Describe() => "you may put the targeted card on top of your library";
    internal override TargetedEntryProtocol Protocol => TargetedEntryPrograms.GraveyardLibraryTop;
    internal override IEffect AcceptedEffect { get; } = new PutOwnGraveyardCardOnTop();

    internal DecisionOption[] Options(bool commander) => commander
        ? [.. Protocol.OptionalOptions(), new(CommanderOption, CommanderLabel)] : Protocol.OptionalOptions();

    private sealed class PutOwnGraveyardCardOnTop : EffectComponent
    {
        public override string Id => "put_own_graveyard_card_on_library_top";
        public override string Describe() => "put the targeted card on top of your library";
        public override void Resolve(EffectContext context)
        {
            if (context.TargetOrNull(0) is { } card && card.Owner == context.Controller
                && card.Zone == ZoneId.Of(ZoneKind.Graveyard, context.Controller))
                context.Runtime.MoveCardToLibraryTop(card.Id, context.Controller);
        }
    }
}
