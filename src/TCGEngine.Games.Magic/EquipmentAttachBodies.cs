// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Trigger bodies that attach Equipment to the trigger's own creature (CR 701.3, 301.5c: an effect attaches; control of the
/// Equipment does not change) and Cloud, Ex-SOLDIER's count of equipped attackers:
/// "attach up to one target Equipment you control to it" (Cloud), "you may attach any number of target Equipment to it"
/// (Armory Automaton; choosing no target is declining), "draw a card for each equipped attacking creature you control.
/// Then if ~ has power 7 or greater, create two Treasure tokens."
/// </summary>
internal static partial class EquipmentAttachBodies
{
    [GeneratedRegex(@"\A(?:you may )?attach (?<count>up to one|any number of) target Equipments?(?<mine> you control)? to it(?: \(Control of Equipment doesn't change\.\))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttachSentence();

    [GeneratedRegex(@"\Adraw a card for each equipped attacking creature you control\. [Tt]hen if (?<who>.+?) has power (?<n>\d+) or greater, create (?<c>a|two|three) Treasure tokens?\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttackDrawSentence();

    private static bool IsSelf(string who, string cardName) =>
        who == cardName || who == "this creature" || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')];

    internal static bool IsEquipmentOnBattlefield(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && EquipmentAttachment.IsEquipment(state.Cards.GetDefinition(id));

    /// <summary>The targeted attach body; the caller's target spec carries the zero-target (declining) choice.</summary>
    internal static TargetedBody? ReadTargeted(string text)
    {
        if (AttachSentence().Match(text) is not { Success: true } match) return null;
        var mine = match.Groups["mine"].Success;
        var one = match.Groups["count"].Value == "up to one";
        var slot = new TargetSpec(mine ? "Equipment you control" : "Equipment",
            (state, chooser, id) => IsEquipmentOnBattlefield(state, id) && (!mine || state.Cards.Get(id).Controller == chooser));
        return new TargetedBody(new UpToTargetsSpec(slot, one ? 1 : 60, 0), [new EachTargetEffect(one ? 1 : 60, [new AttachTargetEquipmentToSourceEffect()])]);
    }

    internal static IReadOnlyList<IEffect>? ReadAttackDraw(string text, string cardName)
    {
        if (AttackDrawSentence().Match(text) is not { Success: true } match || !IsSelf(match.Groups["who"].Value, cardName)
            || !int.TryParse(match.Groups["n"].Value, out var power)) return null;
        var count = match.Groups["c"].Value switch { "a" => 1, "two" => 2, _ => 3 };
        return [new DrawCardsEffect(new EquippedAttackingCreaturesValue()), new TreasuresIfSourcePowerEffect(power, count)];
    }
}

/// <summary>Attaches the one target Equipment to the resolving trigger's source creature.</summary>
internal sealed class AttachTargetEquipmentToSourceEffect : EffectComponent
{
    public override string Id => "equipment:attach-target-to-source";
    public override string Describe() => "attach target Equipment to this creature";

    public override void Resolve(EffectContext context)
    {
        if (context.Targets.Count == 1)
            EquipmentAttachment.AttachByEffect(context.State, context.Targets[0], context.Resolution.Source);
    }
}

/// <summary>"each equipped attacking creature you control": attacking creatures of the controller with an Equipment attached.</summary>
internal sealed record EquippedAttackingCreaturesValue : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(card => card.IsAttacking && card.Controller == resolution.Controller
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && state.Battlefields.Any(equipment => equipment.AttachedTo == card.Id && EquipmentAttachment.IsEquipment(state.Cards.GetDefinition(equipment.Id))));

    public string Describe() => "the number of equipped attacking creatures you control";
}

/// <summary>"Then if ~ has power N or greater, create C Treasure tokens." (power read when the instruction is performed).</summary>
internal sealed class TreasuresIfSourcePowerEffect(int power, int count) : EffectComponent, IDeclaresCardDependency
{
    public IEnumerable<string> DefinitionIds => [TreasureSpellRecipe.Treasure.DefinitionId];
    public override string Id => $"treasures-if-source-power:{power}:{count}";
    public override string Describe() => $"if this creature has power {power} or greater, create {count} Treasure token(s)";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
            && MagicRules.PowerOf(context.State, source) >= power)
            new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, new StaticValue(count)).Resolve(context);
    }
}
