// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AAdd two mana in any combination of colors\. Draw a card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch37Manamorphose();

    [GeneratedRegex(@"\ATarget player shuffles their graveyard into their library\. Draw a card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch37TargetGraveyardShuffle();

    [GeneratedRegex(@"\ATap target creature\. Scry 1\. Draw a card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch37TapScryDraw();

    [GeneratedRegex(@"\ATarget creature becomes (?<color>red|blue|green|white)(?: and (?:gains haste|gets \+(?<p>\d+)/\+(?<t>\d+)))? until end of turn\.(?<after> Untap that creature\.| Tap that creature\.)? Draw a card\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch37Wisps();

    private static bool IsBatch37SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.All(type => type.Equals(MagicCardTypes.Instant, StringComparison.OrdinalIgnoreCase)
            || type.Equals(MagicCardTypes.Sorcery, StringComparison.OrdinalIgnoreCase)
            || type.Equals("Arcane", StringComparison.OrdinalIgnoreCase));

    private static string? Batch37ProgramText(CardDefinition definition)
    {
        if (ProgramText(definition) is { } program) return program.Trim();
        var fields = definition.OracleText.Split('$', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(field => { var clean = ReminderText().Replace(field, string.Empty).Trim(); return clean.Length == 0 ? clean : clean.EndsWith('.') ? clean : clean + "."; })
            .Where(field => field.Length > 0).ToArray();
        return fields.Length == 0 ? null : string.Join(" ", fields);
    }

    private static bool TryReadBatch37Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch37SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        var text = Batch37ProgramText(definition);
        if (text is null) return false;
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch37Manamorphose().IsMatch(text))
        {
            ability = Program([], [new AddAnyColorManaEffect(2, then: [new DrawCardsEffect(1)])]);
            return true;
        }
        if (Batch37TargetGraveyardShuffle().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()], [new ShuffleTargetGraveyardIntoLibraryEffect(), new DrawCardsEffect(1)]);
            return true;
        }
        if (Batch37TapScryDraw().IsMatch(text))
        {
            ability = Program([TargetFor("creature")], [new TapTargetEffect(), new ScryChoiceEffect(1, then: [new DrawCardsEffect(1)])]);
            return true;
        }
        if (Batch37Wisps().Match(text) is { Success: true } wisps)
        {
            var effects = new List<IEffect> { new BecomeColorUntilEndOfTurnEffect(wisps.Groups["color"].Value) };
            if (wisps.Value.Contains("gains haste", StringComparison.Ordinal))
                effects.Add(new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Haste));
            if (wisps.Groups["p"].Success)
                effects.Add(new ModifyStatsEffect(int.Parse(wisps.Groups["p"].Value, System.Globalization.CultureInfo.InvariantCulture),
                    int.Parse(wisps.Groups["t"].Value, System.Globalization.CultureInfo.InvariantCulture), "until end of turn"));
            if (wisps.Groups["after"].Value == " Untap that creature.")
                effects.Add(new UntapTargetEffect());
            if (wisps.Groups["after"].Value == " Tap that creature.")
                effects.Add(new TapTargetEffect());
            effects.Add(new DrawCardsEffect(1));
            ability = Program([TargetFor("creature")], effects.ToArray());
            return true;
        }
        return false;
    }
}

/// <summary>"Target player shuffles their graveyard into their library." (Clear the Mind, Learn from the Past).</summary>
internal sealed class ShuffleTargetGraveyardIntoLibraryEffect : EffectComponent
{
    public override string Id => "shuffle_target_graveyard_into_library";
    public override string Describe() => "target player shuffles their graveyard into their library";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } target) return;
        var library = ZoneId.Of(ZoneKind.Library, target.Id);
        foreach (var card in context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, target.Id)).Order.ToArray())
            context.Runtime.MoveCard(card, library);
        context.Runtime.Shuffle(library);
        context.Log($"{target.Id} shuffles their graveyard into their library.");
    }
}

/// <summary>"Target creature becomes red until end of turn." (the Wisps cycle): a cleanup-bound color stamp.</summary>
internal sealed class BecomeColorUntilEndOfTurnEffect(string colorName) : EffectComponent
{
    internal string ColorName { get; } = colorName;
    public override string Id => $"becomes-color-until-eot:{ColorName}";
    public override string Describe() => $"target creature becomes {ColorName} until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        BecomeColorStatics.StampUntilEndOfTurn(target, ColorName, context.State.TurnNumber);
        context.Log(FormattableString.Invariant($"{MagicCardNames.Name(context, target)} becomes {ColorName} until end of turn."));
    }
}
