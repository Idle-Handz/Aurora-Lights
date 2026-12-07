using System.Xml.Linq;
using System.Text;
using Aurora.Tests.Helpers;
using Builder.Data;
using Builder.Presentation;
using Builder.Presentation.Models;
using Builder.Presentation.Services;
using Builder.Presentation.Services.Data;

namespace Aurora.Tests.Tests;

public sealed class SavedWeaponProficiencyUsageTests
{
    private const string Group = "ID_PROFICIENCY_WEAPON_PROFICIENCY_MARTIAL_MELEE_WEAPONS";
    private const string Katana = "ID_WIKI_PROFICIENCY_WEAPON_PROFICIENCY_KATANA";

    private static XElement Build(string equipment = "", string features = "") => XElement.Parse($"""
        <build><elements><element type="Class" registered="PALADIN">
          <element type="Proficiency" id="{Group}">
            <element type="Proficiency" id="{Katana}" name="Weapon Proficiency (Katana)"/>
          </element>{features}
        </element></elements><equipment>{equipment}</equipment>
        <sum><element type="Proficiency" id="{Katana}"/></sum></build>
        """);

    private static ElementBase Definition(string id, string type = "Feat", string body = "") => new(id, type, "Test", id)
    {
        ElementNodeString = $"<element id='{id}' type='{type}'>{body}</element>"
    };

    private static ElementBase[] Catalog(params ElementBase[] additions) =>
    [Definition("PALADIN", "Class"), Definition(Group, "Proficiency",
        $"<rules><grant type='Proficiency' id='{Katana}'/></rules>"), .. additions];

    private static HashSet<string> Unused(XElement build, params ElementBase[] additions) =>
        SavedWeaponProficiencyUsage.FindUnused(build,
            CharacterLoadValidation.FindMissing(build, ["PALADIN", Group]), Catalog(additions));

    [Fact]
    public void ExtraInheritedWeaponProficiencyDoesNotMatterForOrdinaryEquipment()
    {
        var build = Build("<item id='LONGSWORD'><details><name>Katana</name></details></item>");
        var weapon = Definition("LONGSWORD", "Weapon",
            "<setters><set name='proficiency'>ID_PROFICIENCY_WEAPON_PROFICIENCY_LONGSWORD</set></setters>");
        Unused(build, weapon).Should().Equal([Katana], "custom item names do not change their proficiency");
    }

    [Theory]
    [InlineData("")]
    [InlineData("<equipped location='Primary Hand'>true</equipped>")]
    [InlineData("<stored location='#1'>true</stored>")]
    public void CorrespondingWeaponNeedsItsProficiencyRegardlessOfEquipmentState(string state)
    {
        var build = Build($"<item id='WEAPON'>{state}</item>");
        Unused(build, Definition("WEAPON", "Weapon",
            $"<setters><set name='proficiency'>{Katana}</set></setters>")).Should().BeEmpty();
    }

    [Fact]
    public void UnknownInventoryOrAdornerCannotEstablishUnusedProficiency()
    {
        Unused(Build("<item id='UNAVAILABLE_WEAPON'/>")).Should().BeEmpty();
        Unused(Build("<item id='WEAPON'><items><adorner id='UNAVAILABLE_ADORNER'/></items></item>"),
            Definition("WEAPON", "Weapon")).Should().BeEmpty();
    }

    [Theory]
    [InlineData("<requirements>{0}</requirements>")]
    [InlineData("<prerequisite>{0}</prerequisite>")]
    [InlineData("<rules><stat name='bonus' value='1' requirements='!{0}'/></rules>")]
    [InlineData("<rules><select name='Technique' type='Feat' supports='{0}'/></rules>")]
    public void SavedFeatureDependingOnProficiencyKeepsTheWarning(string body)
    {
        var build = Build(features: "<element type='Feat' registered='FEATURE'/>");
        Unused(build, Definition("FEATURE", body: string.Format(body, Katana))).Should().BeEmpty();
    }

    [Fact]
    public void SavedSpellsAndRuntimeSettersAlsoCountAsConsumers()
    {
        var build = Build();
        build.Add(XElement.Parse("<magic><spellcasting><spells><spell id='SPELL'/></spells></spellcasting></magic>"));
        Unused(build, Definition("SPELL", "Spell", $"<requirements>{Katana}</requirements>")).Should().BeEmpty();
        var weapon = Definition("WEAPON", "Weapon");
        weapon.ElementSetters.Add(new("proficiency", Katana));
        Unused(Build("<item id='WEAPON'/>"), weapon).Should().BeEmpty();
    }

    [Fact]
    public void UnselectedCatalogConsumersAndLongerIdsDoNotMakeAProficiencyUsed()
    {
        var unrelated = Definition("NOT_OWNED", "Weapon", $"<setters><set name='proficiency'>{Katana}</set></setters>");
        var feature = Definition("FEATURE", body: $"<requirements>{Katana}_OTHER</requirements>");
        Unused(Build(features: "<element type='Feat' registered='FEATURE'/>"), unrelated, feature).Should().Equal(Katana);
    }

    [Fact]
    public void ExplicitChoiceOrGrantOutsideAWeaponGroupRemainsRequired()
    {
        Unused(Build(features: $"<element type='Proficiency' registered='{Katana}'/>")).Should().BeEmpty();
        Unused(Build(features: $"<element type='Proficiency' id='{Katana}'/>")).Should().BeEmpty();
    }

    [Fact]
    public void SummaryOnlyProficiencyAndMissingGroupsRemainRequired()
    {
        var build = Build();
        build.Element("elements")!.RemoveNodes();
        Unused(build).Should().BeEmpty();
        build = Build();
        var missing = CharacterLoadValidation.FindMissing(build, ["PALADIN"]);
        SavedWeaponProficiencyUsage.FindUnused(build, missing, [Definition("PALADIN", "Class")]).Should().BeEmpty();
    }

    [Fact]
    public void InstalledButUnrestoredOrAliasedDefinitionsKeepTheirDiagnostics()
    {
        Unused(Build(), Definition(Katana, "Proficiency")).Should().BeEmpty();
        using var aliases = ElementIdAliases.BeginScope();
        ElementIdAliases.Set([new(Katana, "RENAMED")]);
        Unused(Build(), Definition("RENAMED", "Proficiency")).Should().BeEmpty();
    }

    [Fact]
    public void UnknownFeatureAndNonProficiencyGrantsAreNotSilentlyIgnored()
    {
        Unused(Build(features: "<element type='Feat' registered='UNKNOWN_FEATURE'/>")).Should().BeEmpty();
        var build = Build();
        build.Descendants("element").Single(n => (string?)n.Attribute("id") == Katana && n.Parent?.Name != "sum")
            .SetAttributeValue("type", "Feat");
        Unused(build).Should().BeEmpty();
    }

    [Fact]
    public void UnusedReferencesSurviveSavingAndBecomeRequiredWhenAWeaponIsAdded()
    {
        var saved = Build();
        var ignored = Unused(saved);
        var recovery = new UnresolvedCharacterBuild(saved, ignored, ["PALADIN", Group]);
        var rewritten = Build();
        rewritten.Descendants("element").Where(n => (string?)n.Attribute("id") == Katana).Remove();
        recovery.MergeInto(rewritten, ["PALADIN", Group]);
        recovery.MergeInto(rewritten, ["PALADIN", Group]);
        rewritten.Element("sum")!.Elements().Should().ContainSingle();
        Unused(rewritten).Should().Equal(Katana);
        rewritten.Element("equipment")!.Add(XElement.Parse("<item id='WEAPON'/>"));
        Unused(rewritten, Definition("WEAPON", "Weapon",
            $"<setters><set name='proficiency'>{Katana}</set></setters>")).Should().BeEmpty();
    }

    [Fact]
    public async Task PaladinLoadAndSerializationRetainUnusedReferencesWithoutPartialLoad()
    {
        await ContentFixture.EnsureAvailableAsync();
        ContentFixture.SkipIfUnavailable();
        const string extra = "ID_TEST_UNUSED_WEAPON_PROFICIENCY";
        DataManager.Current.ElementsCollection.Should().NotContain(e => e.Id == extra);
        // This fixture also references optional race/background books. Start with the
        // reconstructed Paladin so this regression needs only the bundled test catalog.
        await new CharacterFile(ContentFixture.GetCharacterFixturePath("prepared-paladin.dnd5e")).Load();
        string path = Path.Combine(Path.GetTempPath(), $"unused-weapon-proficiency-{Guid.NewGuid():N}.dnd5e");
        var document = XDocument.Parse(Encoding.UTF8.GetString(
            new CharacterFile(path).SerializeCharacter(CharacterManager.Current.Character)).TrimStart('\uFEFF'));
        var build = document.Root!.Element("build")!;
        build.Element("elements")!.Descendants("element").First(n => (string?)n.Attribute("id") == Group)
            .Add(new XElement("element", new XAttribute("type", "Proficiency"), new XAttribute("id", extra),
                new XAttribute("name", "Weapon Proficiency (Extra test weapon)")));
        build.Element("sum")!.Add(new XElement("element", new XAttribute("type", "Proficiency"), new XAttribute("id", extra)));
        try
        {
            document.Save(path);
            var file = new CharacterFile(path);
            var loaded = await file.Load();
            loaded.Success.Should().BeTrue(loaded.Message);
            var rewritten = XDocument.Parse(Encoding.UTF8.GetString(file.SerializeCharacter(CharacterManager.Current.Character)).TrimStart('\uFEFF'));
            rewritten.Root!.Element("build")!.Element("sum")!.Elements("element")
                .Count(n => (string?)n.Attribute("id") == extra).Should().Be(1);
            rewritten.Save(path);
            (await new CharacterFile(path).Load()).Success.Should().BeTrue();
        }
        finally
        {
            await CharacterManager.Current.New(false);
            File.Delete(path);
        }
    }
}
