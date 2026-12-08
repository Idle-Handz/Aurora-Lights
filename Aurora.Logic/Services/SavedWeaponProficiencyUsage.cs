using System.Xml.Linq;
using Builder.Data;
using Builder.Data.Rules;

namespace Builder.Presentation.Services;

/// <summary>Separates unused catalog expansion from proficiency a saved character needs.</summary>
internal static class SavedWeaponProficiencyUsage
{
    private static readonly HashSet<string> WeaponGroups = new(StringComparer.Ordinal)
    {
        "ID_PROFICIENCY_WEAPON_PROFICIENCY_SIMPLE_WEAPONS",
        "ID_PROFICIENCY_WEAPON_PROFICIENCY_SIMPLE_MELEE_WEAPONS",
        "ID_PROFICIENCY_WEAPON_PROFICIENCY_SIMPLE_RANGED_WEAPONS",
        "ID_PROFICIENCY_WEAPON_PROFICIENCY_MARTIAL_WEAPONS",
        "ID_PROFICIENCY_WEAPON_PROFICIENCY_MARTIAL_MELEE_WEAPONS",
        "ID_PROFICIENCY_WEAPON_PROFICIENCY_MARTIAL_RANGED_WEAPONS"
    };

    internal static HashSet<string> FindUnused(XElement build,
        IReadOnlyList<CharacterLoadValidation.MissingElement> missing, IEnumerable<ElementBase> catalog)
        => FindUnused(build, missing.Select(e => e.Id), catalog, onlyMissing: true);

    /// <summary>Prunes only the serialized build, after recovery and client extensions are merged.</summary>
    internal static bool RemoveUnused(XElement character, IEnumerable<ElementBase> catalog)
    {
        if (character.Element("build") is not { } build) return false;
        var candidates = (build.Element("elements")?.Descendants("element") ?? []).Select(Id);
        var clientState = new XElement("client-state", character.Elements().Where(e =>
            e.Name != "build" && e.Name != "information" && e.Name != "display-properties" && e.Name != "sources"));
        var unused = FindUnused(build, candidates, catalog, onlyMissing: false, clientState);
        if (unused.Count == 0) return false;
        (build.Element("elements")?.Descendants("element") ?? [])
            .Where(n => unused.Contains(Id(n)) && IsCharacterUsage(n) &&
                !string.Equals((string?)n.Attribute("isList"), "true", StringComparison.OrdinalIgnoreCase)).Remove();
        if (build.Element("sum") is { } sum)
        {
            sum.Elements("element").Where(n => unused.Contains(Id(n))).Remove();
            sum.SetAttributeValue("element-count", sum.Elements("element").Count());
        }
        return true;
    }

    private static HashSet<string> FindUnused(XElement build, IEnumerable<string> candidates,
        IEnumerable<ElementBase> catalog, bool onlyMissing, XElement? clientState = null)
    {
        var unused = new HashSet<string>(StringComparer.Ordinal);
        var candidateIds = candidates.Distinct(StringComparer.Ordinal).ToArray();
        if (candidateIds.Length == 0) return unused;
        var definitions = catalog.GroupBy(e => e.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        ElementBase? Resolve(string id) => definitions.GetValueOrDefault(id) ??
            (ElementIdAliases.TryGetTarget(id, out string target) ? definitions.GetValueOrDefault(target) : null);

        var nodes = (build.Element("elements")?.Descendants("element") ?? [])
            .Where(n => !string.Equals((string?)n.Attribute("isList"), "true", StringComparison.OrdinalIgnoreCase) && IsCharacterUsage(n))
            .Where(n => !string.IsNullOrWhiteSpace(Id(n))).ToArray();
        var occurrences = nodes.GroupBy(Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        foreach (string id in candidateIds)
        {
            // Explicit choices and broad groups always remain. Load diagnostics also keep
            // installed definitions that failed to restore. Saving may omit passive installed
            // leaves, but a proficiency with its own rules is character behavior worth retaining.
            if (WeaponGroups.Contains(id) ||
                !occurrences.TryGetValue(id, out var saved) ||
                saved.Length < (build.Element("sum")?.Elements("element").Count(n => Id(n) == id) ?? 0) ||
                !saved.All(n => (string?)n.Attribute("type") == "Proficiency" &&
                    n.Attribute("registered") is null && !n.Elements("element").Any() &&
                    n.Parent is { } parent && (string?)parent.Attribute("type") == "Proficiency" &&
                    WeaponGroups.Contains(Id(parent)))) continue;
            var definition = Resolve(id);
            if (definition is not null && (onlyMissing || HasOwnRules(definition))) continue;
            unused.Add(id);
        }
        if (unused.Count == 0) return unused;

        // Examine all saved inventory, including unequipped/stored items and adorners, and
        // other saved choices such as spells/companions. An unknown consumer prevents proving
        // these grants unused; never infer a weapon's proficiency from its name or ID prefix.
        var otherState = new XElement("state", build.Elements().Where(n => n.Name != "elements" && n.Name != "sum"));
        if (clientState is not null) otherState.Add(new XElement(clientState));
        var usedIds = nodes.Select(Id)
            .Concat((build.Element("sum")?.Elements("element") ?? []).Where(n => (string?)n.Attribute("type") != "Source").Select(Id))
            .Concat(otherState.Descendants().Attributes("id").Select(a => a.Value))
            .Where(id => !string.IsNullOrWhiteSpace(id) && !unused.Contains(id))
            .Distinct(StringComparer.Ordinal).ToArray();
        var consumers = new List<string> { otherState.ToString(SaveOptions.DisableFormatting) };
        var pending = new Queue<string>(usedIds);
        while (true)
        {
            while (pending.TryDequeue(out string? id))
            {
                var definition = Resolve(id);
                if (definition is null) return new(StringComparer.Ordinal);
                consumers.Add(definition.Requirements ?? "");
                consumers.Add(definition.Prerequisite ?? "");
                consumers.AddRange(definition.Supports);
                consumers.AddRange(definition.ElementSetters.Select(s => s.Value));
                foreach (GrantRule grant in definition.GetGrantRules())
                {
                    consumers.Add(grant.Attributes.Requirements ?? "");
                    if (!WeaponGroups.Contains(definition.Id)) consumers.Add(grant.Attributes.Id ?? "");
                }
                string? xml = definition.ElementNodeString ?? definition.ElementNode?.OuterXml;
                if (string.IsNullOrWhiteSpace(xml))
                {
                    // Generated proxies have grant rules but no XML. Other opaque rules cannot
                    // establish that a proficiency is unused.
                    if (definition.Rules.Any(r => r is not GrantRule)) return new(StringComparer.Ordinal);
                    continue;
                }
                XElement element;
                try { element = XElement.Parse(xml); }
                catch (System.Xml.XmlException) { return new(StringComparer.Ordinal); }
                if (WeaponGroups.Contains(definition.Id))
                    foreach (var grant in element.Descendants("grant").Where(n => (string?)n.Attribute("type") == "Proficiency"))
                        grant.Attribute("id")?.Remove(); // Expansion itself is not a consumer.
                consumers.Add(element.ToString(SaveOptions.DisableFormatting));
            }
            // A used proficiency can itself depend on another candidate. Follow those
            // dependencies before pruning instead of considering the candidates in isolation.
            var needed = unused.Where(id => consumers.Any(text => References(text, id) ||
                (Resolve(id) is { } definition && definition.Id != id && References(text, definition.Id)))).ToArray();
            if (needed.Length == 0) break;
            unused.ExceptWith(needed);
            if (unused.Count == 0) break;
            foreach (string id in needed) pending.Enqueue(id);
            consumers.Clear();
        }
        return unused;
    }

    private static bool HasOwnRules(ElementBase definition)
    {
        if (definition.HasRules || definition.HasSpellcastingInformation || definition.HasEquipment) return true;
        string? xml = definition.ElementNodeString ?? definition.ElementNode?.OuterXml;
        if (string.IsNullOrWhiteSpace(xml)) return false;
        try { return XElement.Parse(xml).Descendants("rules").Elements().Any(); }
        catch (System.Xml.XmlException) { return true; }
    }

    private static string Id(XElement node) => (string?)node.Attribute("registered") ?? (string?)node.Attribute("id") ?? "";

    private static bool IsCharacterUsage(XElement node)
    {
        var chain = node.AncestorsAndSelf().TakeWhile(n => n.Name == "element").ToArray();
        return (string?)chain[^1].Attribute("type") != "Source" || chain.Any(n =>
            (string?)n.Attribute("type") != "Source" && !string.IsNullOrWhiteSpace((string?)n.Attribute("registered")));
    }

    private static bool References(string text, string id)
    {
        static bool IdCharacter(char c) => char.IsLetterOrDigit(c) || c is '_' or '-';
        for (int start = 0; (start = text.IndexOf(id, start, StringComparison.Ordinal)) >= 0; start += id.Length)
            if ((start == 0 || !IdCharacter(text[start - 1])) &&
                (start + id.Length == text.Length || !IdCharacter(text[start + id.Length]))) return true;
        return false;
    }
}
