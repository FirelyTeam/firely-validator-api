/*
 * Copyright (c) 2024, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 *
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */

using FluentAssertions;
using Hl7.Fhir.ElementModel;
using Hl7.Fhir.Model;
using Hl7.Fhir.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;

namespace Firely.Fhir.Validation.Tests
{
    /// <summary>
    /// Slices and default buckets without elements must report real locations and must not crash.
    /// </summary>
    [TestClass]
    public class EmptySliceLocationTests
    {
        private const string MISSING = "http://example.org/missing";

        private static FixedValidator isValue(string value) => new(new FhirString(value).ToPocoNode());

        private static SliceValidator slicing(IAssertion @default, params SliceValidator.SliceCase[] slices) =>
            new(ordered: false, defaultAtEnd: false, @default, slices);

        private static SliceValidator nested(bool required) => slicing(ResultAssertion.SUCCESS,
            new SliceValidator.SliceCase("inner", isValue("x"), new CardinalityValidator(required ? 1 : 0, 1), required));

        private static ValidationSettings settings() => ValidationSettings.BuildMinimalContext(schemaResolver: new TestResolver());

        private static ResultReport validate(SliceValidator validator, params string[] given) => validate(validator, settings(), given);

        private static ResultReport validate(SliceValidator validator, ValidationSettings context, params string[] given)
        {
            var name = new HumanName { GivenElement = given.Select(g => new FhirString(g)).ToList() }.ToPocoNode();
            var list = (PocoListNode)name.Child("given")!;
            return validator.Validate(list, context, new ValidationState());
        }

        private static (int, string?)[] issues(ResultReport report) =>
            report.Evidence.OfType<IssueAssertion>().Select(i => (i.IssueNumber, i.Location)).ToArray();

        [TestMethod]
        public void Unused_default_with_a_nested_slicing_group_does_not_throw()
        {
            var result = validate(slicing(nested(required: false),
                new SliceValidator.SliceCase("a", isValue("a"), ResultAssertion.SUCCESS)), "a");

            result.IsSuccessful.Should().BeTrue();
        }

        [TestMethod]
        public void Error_from_an_unused_default_is_located_at_parent_plus_name()
        {
            var result = validate(slicing(new SchemaReferenceValidator(MISSING),
                new SliceValidator.SliceCase("a", isValue("a"), ResultAssertion.SUCCESS)), "a");

            issues(result).Should().Equal((Issue.UNAVAILABLE_REFERENCED_PROFILE.Code, "HumanName.given"));
        }

        [TestMethod]
        public void Contents_of_a_resolvable_schema_in_an_unused_default_are_not_validated()
        {
            const string PRESENT = "http://example.org/present";
            var resolver = new TestResolver() { new ElementSchema(PRESENT, nested(required: true)) };
            var validator = slicing(new SchemaReferenceValidator(PRESENT),
                new SliceValidator.SliceCase("a", isValue("a"), ResultAssertion.SUCCESS));

            var result = validate(validator, ValidationSettings.BuildMinimalContext(schemaResolver: resolver), "a");

            issues(result).Should().BeEmpty();
        }

        [TestMethod]
        public void Error_from_an_unused_slice_is_located_at_parent_plus_name()
        {
            var result = validate(slicing(ResultAssertion.SUCCESS,
                new SliceValidator.SliceCase("a", isValue("a"), new SchemaReferenceValidator(MISSING))), "b");

            issues(result).Should().Equal((Issue.UNAVAILABLE_REFERENCED_PROFILE.Code, "HumanName.given"));
        }

        [TestMethod]
        public void Filled_slices_and_filled_default_keep_their_element_locations()
        {
            var result = validate(slicing(isValue("z"),
                new SliceValidator.SliceCase("a", isValue("a"), new SchemaReferenceValidator(MISSING))), "b", "a");

            issues(result).Select(i => i.Item2).Should().BeEquivalentTo("HumanName.given[0]", "HumanName.given[1]");
        }

        private static ResultReport select(IAssertion condition) =>
            new PathSelectorValidator("name", condition).Validate(new Patient().ToPocoNode(), settings(), new ValidationState());

        [TestMethod]
        public void Empty_selection_does_not_match_a_condition_with_a_required_slice()
        {
            select(nested(required: true)).IsSuccessful.Should().BeFalse();
        }

        [TestMethod]
        public void Empty_selection_matches_a_condition_with_only_optional_slices()
        {
            select(nested(required: false)).IsSuccessful.Should().BeTrue();
        }

        [TestMethod]
        public void Empty_selection_does_not_match_a_fixed_value_condition()
        {
            select(isValue("x")).IsSuccessful.Should().BeFalse();
        }

        [TestMethod]
        public void Empty_selection_matches_a_cardinality_zero_condition()
        {
            select(new CardinalityValidator(0, 0)).IsSuccessful.Should().BeTrue();
        }
    }
}
