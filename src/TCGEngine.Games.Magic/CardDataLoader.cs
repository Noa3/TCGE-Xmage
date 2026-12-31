// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Loads cards from JSON into a live <see cref="MagicCardPool"/>.
///
/// The behaviour ids are the extension point. A data file names an already-implemented behaviour
/// ("burn:3", "draw:2", "vanilla", "tap_mana:Green") and the loader composes the card from it. That
/// is what lets a new card be added without touching C#, while an unimplemented mechanic fails
/// loudly rather than producing a card that does nothing in a match.
/// </summary>
public static class CardDataLoader
{
    /// <summary>Format version this loader understands. A newer file is refused, not guessed at.</summary>
    public const string SupportedFormatVersion = "1";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>The outcome of a load, including every problem found. Never throws for bad data.</summary>
    public sealed record LoadReport(
        IReadOnlyList<CardDefinition> Added,
        IReadOnlyList<CardDefinition> Replaced,
        IReadOnlyList<string> Errors,
        IReadOnlyList<string> Warnings)
    {
        public bool Success => Errors.Count == 0;

        public string Summary =>
            $"+{Added.Count} added, {Replaced.Count} replaced, {Errors.Count} errors, {Warnings.Count} warnings";
    }

    public static LoadReport LoadJson(string json, MagicCardPool pool, bool allowOverwrite = false)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(pool);

        var errors = new List<string>();
        var warnings = new List<string>();

        CardDataFile? file;
        try
        {
            file = JsonSerializer.Deserialize<CardDataFile>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new LoadReport(
                Array.Empty<CardDefinition>(),
                Array.Empty<CardDefinition>(),
                new[] { $"The file is not valid card data: {ex.Message}" },
                warnings);
        }

        if (file is null)
            return new LoadReport(Array.Empty<CardDefinition>(), Array.Empty<CardDefinition>(), new[] { "The file was empty." }, warnings);

        if (!string.Equals(file.FormatVersion, SupportedFormatVersion, StringComparison.Ordinal))
        {
            errors.Add(
                $"Format version '{file.FormatVersion}' is not supported (this build reads '{SupportedFormatVersion}').");
            return new LoadReport(Array.Empty<CardDefinition>(), Array.Empty<CardDefinition>(), errors, warnings);
        }

        var added = new List<CardDefinition>();
        var replaced = new List<CardDefinition>();

        foreach (var entry in file.Cards)
        {
            var errorsBeforeBuild = errors.Count;
            var built = Build(entry, errors, warnings);
            if (built is null || errors.Count != errorsBeforeBuild)
                continue;

            var existing = pool.GetAllDefinitions().FirstOrDefault(d =>
                string.Equals(d.Id, built.Id, StringComparison.OrdinalIgnoreCase));

            if (existing is not null && !allowOverwrite)
            {
                errors.Add($"'{built.Id}' already exists. Pass allowOverwrite to replace it.");
                continue;
            }

            if (existing is not null)
                replaced.Add(built);
            else
                added.Add(built);

            pool.RegisterOrReplace(built, TimingFor(built));

            // The program above was composed by this loader from its own closed verb vocabulary
            // ("burn:N", "draw:N", "tap_mana:Colour", ...); the data file only chose one of them.
            // Recording that makes a data-defined card module-authored for admission - it executes
            // module code, exactly like a starter recipe - while a data card that names no behaviour
            // keeps its printed text and stays outside the admitted domain.
            if (!string.IsNullOrWhiteSpace(entry.Behaviour))
                pool.MarkModuleRecipes(new[] { built.Id });
        }

        // A deck recipe is whole-file data: rejected rows must not silently disappear from it
        // or cause registration to throw after otherwise valid cards have already been loaded.
        foreach (var deck in errors.Count == 0 ? file.Decks : Enumerable.Empty<string>())
        {
            // Decks are registered as id lists; the pool only stores the card ids that exist.
            var ids = file.Cards.Select(c => c.Id).ToList();
            if (ids.Count > 0)
                pool.RegisterDeck(deck, ids);
        }

        return new LoadReport(added, replaced, errors, warnings);
    }

    public static LoadReport LoadFile(string path, MagicCardPool pool, bool allowOverwrite = false)
    {
        if (!File.Exists(path))
        {
            return new LoadReport(
                Array.Empty<CardDefinition>(),
                Array.Empty<CardDefinition>(),
                new[] { $"No such file: {path}" },
                Array.Empty<string>());
        }

        return LoadJson(File.ReadAllText(path), pool, allowOverwrite);
    }

    private static CardTiming TimingFor(CardDefinition definition)
    {
        if (definition.HasType(MagicCardTypes.Land))
            return CardTiming.MainPhase;

        if (definition.HasType(MagicCardTypes.Instant))
            return CardTiming.Instant;

        if (definition.HasType(MagicCardTypes.Sorcery))
            return CardTiming.MainPhase;

        return CardTiming.MainPhase;
    }

    private static CardDefinition? Build(CardDataEntry entry, List<string> errors, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(entry.Id))
        {
            errors.Add("A card has no id.");
            return null;
        }

        if (string.IsNullOrWhiteSpace(entry.Name))
            warnings.Add($"'{entry.Id}' has no name; falling back to its id.");

        if (entry.Types.Count == 0)
        {
            errors.Add($"'{entry.Id}' has no type. Every card needs at least one type line entry.");
            return null;
        }

        var definition = new CardDefinition
        {
            Id = entry.Id,
            Name = string.IsNullOrWhiteSpace(entry.Name) ? entry.Id : entry.Name,
            OracleText = entry.OracleText ?? string.Empty,
            Types = entry.Types.ToList(),
            Keywords = entry.Keywords.ToList(),
            Tags = entry.Tags.ToList(),
            ManaValue = entry.ManaValue,
            ManaColors = entry.ManaColors.ToList(),
            RulesVersion = "2024.1",

            Stats = entry.Types.Any(t => t.Contains("Creature", StringComparison.OrdinalIgnoreCase))
                ? new CardStats(entry.Power ?? 0, entry.Toughness ?? 0)
                : CardStats.Empty,
        };

        if (definition.HasType(MagicCardTypes.Creature) && entry.Power is null)
            errors.Add($"'{entry.Id}' is a creature but has no power.");

        if (!string.IsNullOrWhiteSpace(entry.Behaviour))
        {
            var effects = ResolveBehaviour(entry, errors);
            if (effects is not null)
            {
                // CardDefinition is a class, so it is rebuilt rather than copied with a `with`
                // expression. Reusing the pool's own clone keeps the two definitions in step.
                definition = MagicCardPool.CloneWithAbilities(
                    definition,
                    new ICardAbility[] { BuildAbility(definition, entry.Behaviour!, effects) });
            }
        }
        else if (!definition.HasType(MagicCardTypes.Land) && !entry.Vanilla)
        {
            warnings.Add($"'{entry.Id}' declares no behaviour and is not vanilla, so it will do nothing when played.");
        }

        return definition;
    }

    private static ICardAbility BuildAbility(CardDefinition definition, string behaviour, IEffect effect) =>
        new ActivatedAbility(
            // Keep the permanent's cast wrapper distinct during fresh snapshot resolution.
            effect is AddManaEffect ? $"{definition.Id}:tap_mana" : $"{definition.Id}:spell",
            effect is AddManaEffect ? $"Tap {definition.Name} for mana" : $"Cast {definition.Name}",
            effect is AddManaEffect ? new ICost[] { new TapCost() } : Array.Empty<ICost>(),
            Array.Empty<ITargetSpec>(),
            new[] { effect },
            isManaAbility: effect is AddManaEffect);

    /// <summary>
    /// Maps a behaviour id onto implemented effects. The grammar is deliberately tiny
    /// ("verb:argument") so a data author can predict what exists.
    /// </summary>
    private static IEffect? ResolveBehaviour(CardDataEntry entry, List<string> errors)
    {
        var behaviour = entry.Behaviour!.Trim();
        var parts = behaviour.Split(':', 2);
        var verb = parts[0].ToLowerInvariant();
        var argument = parts.Length > 1 ? parts[1] : string.Empty;

        switch (verb)
        {
            case "vanilla":
                return new CompositeEffect();

            case "burn":
                if (!int.TryParse(argument, out var burn) || burn <= 0)
                {
                    errors.Add($"'{entry.Id}': burn needs a positive amount, e.g. \"burn:3\".");
                    return null;
                }

                return new DamageTargetEffect(burn);

            case "draw":
                if (!int.TryParse(argument, out var draw) || draw <= 0)
                {
                    errors.Add($"'{entry.Id}': draw needs a positive amount, e.g. \"draw:2\".");
                    return null;
                }

                return new DrawCardsEffect(draw);

            case "lifelink":
            case "gainlife":
                if (!int.TryParse(argument, out var life) || life <= 0)
                {
                    errors.Add($"'{entry.Id}': lifelink needs a positive amount, e.g. \"lifelink:3\".");
                    return null;
                }

                return new ChangeLifeEffect(life);

            case "buff":
            {
                var stats = argument.Split('+', '/', StringSplitOptions.RemoveEmptyEntries);
                if (stats.Length != 2 || !int.TryParse(stats[0], out var power) || !int.TryParse(stats[1], out var toughness))
                {
                    errors.Add($"'{entry.Id}': buff needs power and toughness, e.g. \"buff:3/3\".");
                    return null;
                }

                return new ModifyStatsEffect(power, toughness, "until end of turn");
            }

            case "destroy":
                return new DestroyEffect();

            case "tap_mana":
                if (!Enum.TryParse<MagicColors>(argument, ignoreCase: true, out var color)
                    || !Enum.GetNames<MagicColors>().Contains(argument.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    errors.Add($"'{entry.Id}': tap_mana needs a colour, e.g. \"tap_mana:Green\".");
                    return null;
                }

                return new AddManaEffect(color);

            case "tokens" when entry.Types.Any(t => t.Contains("Creature", StringComparison.OrdinalIgnoreCase)):
                errors.Add($"'{entry.Id}': the behaviour '{behaviour}' is known but not available to data files yet.");
                return null;

            default:
                errors.Add($"'{entry.Id}': unknown behaviour '{behaviour}'. Known: vanilla, burn:N, draw:N, lifelink:N, buff:P/T, destroy, tap_mana:Colour.");
                return null;
        }
    }
}
