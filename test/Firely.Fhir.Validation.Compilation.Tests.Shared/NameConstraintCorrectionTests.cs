/* 
 * Copyright (c) 2026, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 * 
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */

#if R4 || R4B

using FluentAssertions;
using Hl7.Fhir.FhirPath;
using Hl7.FhirPath;
using Hl7.Fhir.Introspection;
using Hl7.Fhir.Model;
using Hl7.Fhir.Specification.Source;
using Hl7.Fhir.Specification.Terminology;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Task = System.Threading.Tasks.Task;

namespace Firely.Fhir.Validation.Compilation.Tests
{
    /// <summary>
    /// The "name" constraint of the canonical resources (e.g. lib-0) is published with matches() and without anchors,
    /// so it also accepts names like '1abc'. The corrected constraints should reject these names.
    /// </summary>
    public class NameConstraintCorrectionTests : IClassFixture<SchemaBuilderFixture>
    {
        private readonly SchemaBuilderFixture _fixture;

        public NameConstraintCorrectionTests(SchemaBuilderFixture fixture) => _fixture = fixture;

        public static IEnumerable<object[]> NameConstraints =>
        [
            ["ActivityDefinition", NameKeys.ActivityDefinition],
            ["CapabilityStatement", "cpb-0"],
            ["ChargeItemDefinition", "cid-0"],
#if R4B
            ["Citation", "cnl-0"],
#endif
            ["CodeSystem", "csd-0"],
            ["CompartmentDefinition", "cpd-0"],
            ["ConceptMap", "cmd-0"],
#if R4
            ["EffectEvidenceSynthesis", "ees-0"],
#endif
            ["EventDefinition", "evd-0"],
            ["Evidence", NameKeys.Evidence],
#if R4B
            ["EvidenceReport", "cnl-0"],
#endif
            ["EvidenceVariable", NameKeys.EvidenceVariable],
            ["ExampleScenario", "esc-0"],
            ["GraphDefinition", "gdf-0"],
            ["ImplementationGuide", "ig-0"],
            ["Library", NameKeys.Library],
            ["Measure", NameKeys.Measure],
            ["MessageDefinition", "msd-0"],
            ["NamingSystem", "nsd-0"],
            ["OperationDefinition", "opd-0"],
            ["PlanDefinition", NameKeys.PlanDefinition],
            ["Questionnaire", "que-0"],
            ["ResearchDefinition", "rsd-0"],
            ["ResearchElementDefinition", "red-0"],
#if R4
            ["RiskEvidenceSynthesis", "rvs-0"],
#endif
            ["SearchParameter", "spd-0"],
            ["StructureDefinition", "sdf-0"],
            ["StructureMap", "smp-0"],
            ["TerminologyCapabilities", "tcp-0"],
            ["TestScript", "tst-0"],
            ["ValueSet", "vsd-0"],
        ];

        // In R4B, the name constraint of these resources has the key cnl-0 instead of its own key
        private static class NameKeys
        {
#if R4
            public const string ActivityDefinition = "adf-0";
            public const string Evidence = "evi-0";
            public const string EvidenceVariable = "evv-0";
            public const string Library = "lib-0";
            public const string Measure = "mea-0";
            public const string PlanDefinition = "pdf-0";
#else
            public const string ActivityDefinition = "cnl-0";
            public const string Evidence = "cnl-0";
            public const string EvidenceVariable = "cnl-0";
            public const string Library = "cnl-0";
            public const string Measure = "cnl-0";
            public const string PlanDefinition = "cnl-0";
#endif
        }

        private static Base createResource(string type, string? name)
        {
            var resource = (Resource)Activator.CreateInstance(ModelInfo.GetTypeForFhirType(type)!)!;
            resource.GetType().GetProperty("Name")?.SetValue(resource, name);
            return resource;
        }

        /// <summary>
        /// Evaluates the invariant like FVA does (see FhirPathValidator): only a result of true is a success,
        /// where Predicate() also accepts an empty result.
        /// </summary>
        private bool isTrue(Base resource, string expression) =>
            _fixture.FpCompiler.Compile(expression).IsTrue(resource.ToPocoNode(), new EvaluationContext());

        [Theory]
        [MemberData(nameof(NameConstraints))]
        public async Task NameConstraintShouldBeAnchored(string type, string key)
        {
            var sd = await _fixture.ResourceResolver.FindStructureDefinitionForCoreTypeAsync(type);
            var expression = sd!.Snapshot!.Element
                .SelectMany(elem => elem.Constraint)
                .Single(ce => ce.Key == key).Expression!;

            isTrue(createResource(type, null), expression).Should().BeTrue("name is optional");

            // ChargeItemDefinition has the constraint, but not the element
            if (ModelInfo.GetTypeForFhirType(type)!.GetProperty("Name") is null)
                return;

            isTrue(createResource(type, "1abc"), expression).Should().BeFalse("a name must start with a capital letter");
            isTrue(createResource(type, "Abc"), expression).Should().BeTrue();
            isTrue(createResource(type, "A"), expression).Should().BeTrue();
            isTrue(createResource(type, "A_b1"), expression).Should().BeTrue();
            isTrue(createResource(type, "Abc def"), expression).Should().BeFalse("a name has no spaces");
            isTrue(createResource(type, new string('A', 255)), expression).Should().BeTrue();
            isTrue(createResource(type, new string('A', 256)), expression).Should().BeFalse("a name has at most 255 characters");
        }

        /// <summary>
        /// FVA treats an empty FHIRPath result of an invariant as a failure. Without the "name.exists() implies" guard,
        /// the anchored expression would reject every resource without a name, while name is optional.
        /// </summary>
        [Theory]
        [MemberData(nameof(NameConstraints))]
        public async Task NameConstraintNeedsTheExistsGuardForAnAbsentName(string type, string key)
        {
            if (ModelInfo.GetTypeForFhirType(type)!.GetProperty("Name") is null)
                return;

            var sd = await _fixture.ResourceResolver.FindStructureDefinitionForCoreTypeAsync(type);
            var guarded = sd!.Snapshot!.Element.SelectMany(elem => elem.Constraint).Single(ce => ce.Key == key).Expression!;
            var unguarded = guarded.Replace("name.exists() implies ", "");

            unguarded.Should().NotBe(guarded);
            isTrue(createResource(type, null), unguarded).Should().BeFalse("an empty result is not true");
            isTrue(createResource(type, null), guarded).Should().BeTrue();
        }

        /// <summary>
        /// Some resource types have another correction as well (a type has a corrector of its own).
        /// These should still get the correction of the name constraint.
        /// </summary>
        [Fact]
        public async Task ResourceTypesWithAnotherCorrectionShouldGetBothCorrections()
        {
            await assertCorrected("Questionnaire", "que-0", "name.exists() implies name.matches('^[A-Z]");
#if R4
            await assertCorrected("Questionnaire", "que-7", "answer is boolean");
#endif
            await assertCorrected("OperationDefinition", "opd-0", "name.exists() implies name.matches('^[A-Z]");
            await assertCorrected("OperationDefinition", "opd-3", "type.memberOf('http://hl7.org/fhir/ValueSet/resource-types')");
#if R4B
            await assertCorrected("StructureDefinition", "sdf-0", "name.exists() implies name.matches('^[A-Z]");
            await assertCorrected("StructureDefinition", "sdf-24", "$this.id.length()");
#endif
        }

        private async Task assertCorrected(string type, string key, string expectedPart)
        {
            var sd = await _fixture.ResourceResolver.FindStructureDefinitionForCoreTypeAsync(type);
            var constraint = sd!.Snapshot!.Element.SelectMany(elem => elem.Constraint).Single(ce => ce.Key == key);

            constraint.Expression.Should().Contain(expectedPart, $"{key} of {type} should be corrected");
        }

        [Fact]
        public async Task NoCoreResourceHasAnUnanchoredNameConstraint()
        {
            var unanchored = new List<string>();

            foreach (var type in ModelInfo.SupportedResources)
            {
                var sd = await _fixture.ResourceResolver.FindStructureDefinitionForCoreTypeAsync(type);
                unanchored.AddRange(sd!.Snapshot!.Element
                    .SelectMany(elem => elem.Constraint)
                    .Where(ce => ce.Expression!.Contains("name.matches('[A-Z]"))
                    .Select(ce => $"{type}.{ce.Key}"));
            }

            unanchored.Should().BeEmpty();
        }

        [Theory]
        [InlineData("Library", "1abc", false)]
        [InlineData("Library", "Abc", true)]
        [InlineData("Library", null, true)]
        [InlineData("Questionnaire", "1abc", false)]
        [InlineData("Questionnaire", "Abc", true)]
        [InlineData("ValueSet", "1abc", false)]
        [InlineData("ValueSet", "Abc", true)]
        public void NameShouldBeValidatedByTheValidator(string type, string? name, bool expectedSuccess)
        {
            var resource = createResource(type, name);
            resource.GetType().GetProperty("Status")!.SetValue(resource, PublicationStatus.Draft);
            if (resource is Library library)
                library.Type = new CodeableConcept("http://terminology.hl7.org/CodeSystem/library-type", "logic-library");

            var validator = new Validator(_fixture.ResourceResolver, new LocalTerminologyService(_fixture.ResourceResolver));
            var outcome = validator.Validate((Resource)resource);

            var nameIssues = outcome.Issue.Where(i => i.Details?.Text?.Contains("-0") == true || i.Diagnostics?.Contains("-0") == true);
            nameIssues.Any().Should().Be(!expectedSuccess, outcome.ToString());
        }
    }
}

#endif
