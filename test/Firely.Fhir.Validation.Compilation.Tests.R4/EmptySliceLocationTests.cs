/*
 * Copyright (c) 2024, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 *
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */

using FluentAssertions;
using Hl7.Fhir.Model;
using Hl7.Fhir.Specification.Source;
using Hl7.Fhir.Specification.Terminology;
using System.Linq;
using Xunit;

namespace Firely.Fhir.Validation.Tests
{
    /// <summary>
    /// Slices without a matching element must report real locations (never 'unknown') and must not crash.
    /// </summary>
    public class EmptySliceLocationTests
    {
        private const string BASE = "http://example.org/fhir/StructureDefinition/";
        private const string URL = BASE + "empty-slice";
        private const string MISSING = BASE + "does-not-exist";
        private const string EXTENSION = "Patient.extension[0]";
        private const string VALUE = EXTENSION + ".value";
        private const string UNRESOLVABLE = "4000";
        private const string NO_MATCH = "1028";

        private static ElementDefinition.TypeRefComponent type(string code, string? profile = null) =>
            new() { Code = code, Profile = profile is null ? [] : [profile] };

        private static ElementDefinition.TypeRefComponent[] plain => [type("string"), type("Quantity")];
        private static ElementDefinition.TypeRefComponent[] broken => [type("string"), type("Quantity", MISSING)];

        private static ElementDefinition element(string id, int min, string max, params ElementDefinition.TypeRefComponent[] types) => new()
        {
            ElementId = id,
            Path = string.Join('.', id.Split('.').Select(p => p.Split(':')[0])),
            Min = min,
            Max = max,
            Type = types.ToList()
        };

        private static ElementDefinition slice(string name, int min, params ElementDefinition.TypeRefComponent[] types)
        {
            var result = element("Extension.value[x]:" + name, min, "1", types);
            result.SliceName = name;
            // No instance in these tests has the value "z", so the named slices stay empty.
            if (name != "@default") result.Pattern = new FhirString("z");
            return result;
        }

        private static ElementDefinition sliced(ElementDefinition definition, ElementDefinition.DiscriminatorType discriminator = ElementDefinition.DiscriminatorType.Value, string path = "$this")
        {
            definition.Slicing = new() { Rules = ElementDefinition.SlicingRules.Open, Discriminator = [new() { Type = discriminator, Path = path }] };
            return definition;
        }

        private static StructureDefinition structure(string url, string type, StructureDefinition.StructureDefinitionKind kind, params ElementDefinition[] snapshot) => new()
        {
            Url = url,
            Name = "EmptySlice",
            Status = PublicationStatus.Draft,
            FhirVersion = FHIRVersion.N4_0_1,
            Kind = kind,
            Abstract = false,
            Type = type,
            BaseDefinition = "http://hl7.org/fhir/StructureDefinition/" + type,
            Derivation = StructureDefinition.TypeDerivationRule.Constraint,
            Snapshot = new() { Element = snapshot.ToList() }
        };

        // A type that refers to an element inside a profile, through the elementdefinition-profile-element extension.
        private static ElementDefinition.TypeRefComponent typeAt(string code, string profile, string elementId)
        {
            var result = type(code, profile);
            result.ProfileElement[0].SetStringExtension("http://hl7.org/fhir/StructureDefinition/elementdefinition-profile-element", elementId);
            return result;
        }

        private static StructureDefinition extension(params ElementDefinition[] value) => extensionAt(URL, value);

        private static StructureDefinition extensionAt(string canonical, params ElementDefinition[] value)
        {
            var url = element("Extension.url", 1, "1", type("uri"));
            url.Fixed = new FhirUri(canonical);

            var result = structure(canonical, "Extension", StructureDefinition.StructureDefinitionKind.ComplexType,
                [element("Extension", 0, "*"), element("Extension.id", 0, "1"), element("Extension.extension", 0, "*", type("Extension")), url, .. value]);
            result.Context = [new() { Type = StructureDefinition.ExtensionContextType.Element, Expression = "Element" }];
            return result;
        }

        private static OperationOutcome validate(Resource instance, string profile, params StructureDefinition[] profiles)
        {
            // The profiles carry hand-made snapshots, which a SnapshotSource would regenerate, so only the core is wrapped in one.
            var source = new MultiResolver(new InMemoryProfileResolver(profiles), new SnapshotSource(ZipSource.CreateValidationSource()));
            return new Validator(source.AsAsync(), new LocalTerminologyService(source.AsAsync())).Validate(instance, profile);
        }

        private static OperationOutcome validatePatient(DataType? value, params StructureDefinition[] profiles)
        {
            // An extension without a value needs some other content, here an element id.
            var patient = new Patient { Extension = [new() { Url = URL, Value = value, ElementId = value is null ? "a" : null }] };

            return validate(patient, "http://hl7.org/fhir/StructureDefinition/Patient", profiles);
        }

        private static (string Code, string Location)[] issuesOf(OperationOutcome outcome) =>
            outcome.Issue.Select(i => (i.Details!.Coding.First().Code!, string.Join('|', i.Expression))).ToArray();

        private static (string Code, string Location)[] validateExtension(DataType? value, params ElementDefinition[] definition) =>
            issuesOf(validatePatient(value, extension(definition)));

        private static ElementDefinition valueX(params ElementDefinition.TypeRefComponent[] types) =>
            sliced(element("Extension.value[x]", 0, "1", types));

        [Theory]
        [InlineData("a")]
        [InlineData(null)]
        public void UnresolvableTypeProfileOfAnUnusedTypeIsReportedAtTheValue(string? value)
        {
            var issues = validateExtension(value is null ? null : new FhirString(value), element("Extension.value[x]", 0, "1", broken));

            issues.Where(i => i.Code == UNRESOLVABLE).Should().Equal((UNRESOLVABLE, VALUE));
            issues.Should().NotContain(i => i.Location.Contains("unknown"));
        }

        [Fact]
        public void OptionalSliceWithoutMatchAndResolvableTypesGivesNoIssues()
        {
            validateExtension(new FhirString("a"), valueX(plain), slice("a", 0, plain)).Should().BeEmpty();
        }

        [Fact]
        public void RequiredSliceWithUnresolvableTypeReportsTheMissingSliceAndTheProfile()
        {
            validateExtension(new FhirString("a"), valueX(plain), slice("a", 1, broken))
                .Should().BeEquivalentTo([(NO_MATCH, EXTENSION), (UNRESOLVABLE, VALUE)]);
        }

        [Fact]
        public void UnresolvableTypeInTheSlicingIntroAndTheSliceIsReportedTwiceAtTheValue()
        {
            validateExtension(new FhirString("a"), valueX(broken), slice("a", 0, broken))
                .Should().Equal((UNRESOLVABLE, VALUE), (UNRESOLVABLE, VALUE));
        }

        [Fact]
        public void RequiredResliceOfAnOptionalSliceWithoutMatchDoesNotCrash()
        {
            var outcome = validatePatient(new FhirString("a"), extension(
                valueX(type("string")), sliced(slice("a", 0, type("string"))), slice("a/b", 1, type("string"))));

            // A second 1028 for 'value:a' is a separate, known defect: deliberately not asserted.
            var issues = issuesOf(outcome);
            issues.Where((_, index) => outcome.Issue[index].Details!.Text!.Contains("value:a/b"))
                .Should().Equal((NO_MATCH, EXTENSION));
            issues.Should().NotContain(i => i.Location.Contains("unknown"));
        }

        [Fact]
        public void UnusedDefaultSliceReportsOnlyTheUnresolvableProfileAtTheValue()
        {
            // "z" matches slice 'a', so nothing is left for the default.
            validateExtension(new FhirString("z"), valueX(plain), slice("a", 0, type("string")), slice("@default", 0, broken))
                .Should().Equal((UNRESOLVABLE, VALUE));
        }

        [Fact]
        public void DiscriminatorSelectingNothingInAConditionWithSlicingDoesNotCrash()
        {
            const string OUTER = BASE + "outer-composition", INNER = BASE + "inner-composition";
            const string SECTION = "Composition.section", SUB = SECTION + ".section";

            var sliceA = element(SECTION + ":a", 0, "*", type("BackboneElement"));
            sliceA.SliceName = "a";
            var outer = structure(OUTER, "Composition", StructureDefinition.StructureDefinitionKind.Resource,
                element("Composition", 0, "*"),
                sliced(element(SECTION, 0, "*", type("BackboneElement")), ElementDefinition.DiscriminatorType.Profile, "section"),
                sliceA,
                element(SECTION + ":a.section", 0, "*", typeAt("BackboneElement", INNER, SUB)));

            var outcome = validate(sectionWithoutSubsections(), OUTER, outer, subsectionProfile(INNER, required: 1));

            // The hand-made snapshots list only a few elements, so unknown-element errors are expected and not asserted.
            outcome.Issue.Should().NotContain(i => i.Details!.Coding.First().Code == NO_MATCH);
            // The referenced profile was resolved, so the nested slicing was reached.
            outcome.Issue.Should().NotContain(i => i.Details!.Coding.First().Code == UNRESOLVABLE && i.Details.Text!.Contains(INNER));
            outcome.Issue.SelectMany(i => i.Expression).Should().NotContain(e => e.Contains("unknown"));
        }

        // Composition.section.section of this profile is sliced on 'title', with slice 's'.
        private static StructureDefinition subsectionProfile(string url, int required)
        {
            const string SECTION = "Composition.section", SUB = SECTION + ".section";

            var sliceS = element(SUB + ":s", required, "1", type("BackboneElement"));
            sliceS.SliceName = "s";
            var title = element(SUB + ":s.title", 1, "1", type("string"));
            title.Fixed = new FhirString("S");

            return structure(url, "Composition", StructureDefinition.StructureDefinitionKind.Resource,
                element("Composition", 0, "*"),
                element(SECTION, 0, "*", type("BackboneElement")),
                sliced(element(SUB, 0, "*", type("BackboneElement")), path: "title"),
                element(SUB + ".title", 0, "1", type("string")),
                sliceS,
                title);
        }

        private static Composition sectionWithoutSubsections() => new()
        {
            Status = CompositionStatus.Final,
            Type = new CodeableConcept { Text = "note" },
            Date = "2024-01-01",
            Author = [new ResourceReference { Display = "author" }],
            Title = "title",
            Section = [new() { Title = "x", Text = new Narrative { Status = Narrative.NarrativeStatus.Generated, Div = "<div xmlns=\"http://www.w3.org/1999/xhtml\">x</div>" } }]
        };

        // Without a required slice the section matches 'a/b', which allows no elements; with one it does not match.
        [Theory]
        [InlineData(1, false)]
        [InlineData(0, true)]
        public void DiscriminatorSelectingNothingInAFilledSliceFollowsTheReferencedSchema(int required, bool matches)
        {
            const string OUTER = BASE + "outer-composition", INNER = BASE + "inner-composition";
            const string SECTION = "Composition.section";

            var sliceA = sliced(element(SECTION + ":a", 0, "*", type("BackboneElement")), ElementDefinition.DiscriminatorType.Profile, "section");
            sliceA.SliceName = "a";
            var titleA = element(SECTION + ":a.title", 1, "1", type("string"));
            titleA.Fixed = new FhirString("x");
            var sliceB = element(SECTION + ":a/b", 0, "0", type("BackboneElement"));
            sliceB.SliceName = "a/b";
            var outer = structure(OUTER, "Composition", StructureDefinition.StructureDefinitionKind.Resource,
                element("Composition", 0, "*"),
                sliced(element(SECTION, 0, "*", type("BackboneElement")), path: "title"),
                element(SECTION + ".title", 0, "1", type("string")),
                sliceA, titleA, sliceB,
                element(SECTION + ":a/b.section", 0, "*", typeAt("BackboneElement", INNER, SECTION + ".section")));

            var outcome = validate(sectionWithoutSubsections(), OUTER, outer, subsectionProfile(INNER, required));

            outcome.Issue.Should().NotContain(i => i.Details!.Coding.First().Code == UNRESOLVABLE);
            outcome.Issue.Where(i => i.Details!.Coding.First().Code == NO_MATCH).Should().HaveCount(matches ? 1 : 0);
        }

        [Theory]
        [InlineData("a")]
        [InlineData(null)]
        public void ReferencedElementOfAnUnusedTypeIsNotValidated(string? value)
        {
            validateExtension(value is null ? null : new FhirString(value),
                    element("Extension.value[x]", 0, "1", type("string"), typeAt("Quantity", URL, "Extension.value[x]")))
                // Without a value the instance itself breaks ext-1 (1012), which is not what is tested here.
                .Where(i => value is not null || i.Code != "1012").Should().BeEmpty();
        }

        [Fact]
        public void RequiredSliceInTheReferencedElementOfAnUnusedTypeIsNotReported()
        {
            const string OTHER = BASE + "referenced";

            var referring = extension(element("Extension.value[x]", 0, "1", type("string"), typeAt("Quantity", OTHER, "Extension.value[x]")));
            var referenced = extensionAt(OTHER, valueX(plain), slice("r", 1, type("string")));

            issuesOf(validatePatient(new FhirString("a"), referring, referenced)).Should().BeEmpty();
        }
    }
}
