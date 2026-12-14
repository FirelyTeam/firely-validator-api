/*
 * Copyright (c) 2026, Firely (info@fire.ly) and contributors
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
using System;
using System.Collections.Generic;

namespace Firely.Fhir.Validation.Tests
{
    internal class MustHaveValueValidatorData : BasicValidatorDataAttribute
    {
        private const string DAR = "http://hl7.org/fhir/StructureDefinition/data-absent-reason";
        private const string NULL_FLAVOR = "http://hl7.org/fhir/StructureDefinition/iso21090-nullFlavor";
        private const string OTHER = "http://example.org/fhir/StructureDefinition/other";

        private static PocoNode withoutValue(params string[] extensionUrls)
        {
            var s = new FhirString();
            foreach (var url in extensionUrls) s.Extension.Add(new Extension(url, new Code("unknown")));
            return s.ToPocoNode();
        }

        private static PocoNode withValue(params string[] extensionUrls)
        {
            var s = new FhirString("a value");
            foreach (var url in extensionUrls) s.Extension.Add(new Extension(url, new Code("unknown")));
            return s.ToPocoNode();
        }

        private static PocoNode withInvalidExtensionUrl()
        {
            // A leniently parsed instance can carry a value of the wrong type in JsonValue.
            var s = new FhirString();
            s.Extension.Add(new Extension { UrlElement = new FhirUri { JsonValue = 42 }, Value = new Code("unknown") });
            return s.ToPocoNode();
        }

        public override IEnumerable<object?[]> GetData()
        {
            var mustHaveValue = new MustHaveValueValidator(mustHaveValue: true);
            var alternatives = new MustHaveValueValidator(mustHaveValue: false, [DAR, NULL_FLAVOR]);
            var issue = Issue.CONTENT_ELEMENT_MUST_HAVE_VALUE_OR_CHILDREN;

            yield return [mustHaveValue, withValue(), true, null, "mustHaveValue: a value is present"];
            yield return [mustHaveValue, withValue(DAR), true, null, "mustHaveValue: extensions may appear next to a value"];
            yield return [mustHaveValue, withoutValue(DAR), false, issue, "mustHaveValue: an extension may not replace the value"];
            yield return [mustHaveValue, new HumanName { Family = "x" }.ToPocoNode(), true, null, "mustHaveValue: does not apply to non-primitives"];

            yield return [alternatives, withValue(OTHER), true, null, "valueAlternatives: no effect when a value is present"];
            yield return [alternatives, withoutValue(DAR), true, null, "valueAlternatives: a listed extension replaces the value"];
            yield return [alternatives, withoutValue(NULL_FLAVOR), true, null, "valueAlternatives: any of the listed extensions will do"];
            yield return [alternatives, withoutValue(OTHER, DAR), true, null, "valueAlternatives: other extensions may appear next to a listed one"];
            yield return [alternatives, withoutValue(OTHER), false, issue, "valueAlternatives: an unlisted extension does not replace the value"];
            yield return [new MustHaveValueValidator(mustHaveValue: false, [DAR + "|5.0.0"]), withoutValue(DAR), true, null, "valueAlternatives: versions of the canonicals are ignored"];
            yield return [alternatives, withInvalidExtensionUrl(), false, issue, "valueAlternatives: an extension url that is not a string does not match, and does not throw"];
        }
    }

    [TestClass]
    public class MustHaveValueValidatorTests : BasicValidatorTests
    {
        [TestMethod]
        public void Constructors()
        {
            var mustHaveValue = new MustHaveValueValidator(mustHaveValue: true);
            mustHaveValue.MustHaveValue.Should().BeTrue();
            mustHaveValue.ValueAlternatives.Should().BeEmpty();
            mustHaveValue.ToJson().ToString().Should().Be("\"mustHaveValue\": true");

            new MustHaveValueValidator(mustHaveValue: true, []).MustHaveValue.Should().BeTrue();

            var alternatives = new MustHaveValueValidator(mustHaveValue: false,
                ["http://example.org/a", "http://example.org/b|1.0", " ", "http://example.org/a"]);
            alternatives.MustHaveValue.Should().BeFalse();
            alternatives.ValueAlternatives.Should().Equal("http://example.org/a", "http://example.org/b");
            alternatives.ToJson().ToString(Newtonsoft.Json.Formatting.None).Should().Be("\"valueAlternatives\":[\"http://example.org/a\",\"http://example.org/b\"]");
        }

        [TestMethod]
        public void InvalidConstructors()
        {
            Action both = () => _ = new MustHaveValueValidator(mustHaveValue: true, ["http://example.org/a"]);
            both.Should().Throw<IncorrectElementDefinitionException>("eld-28 forbids valueAlternatives with mustHaveValue");

            Action neither = () => _ = new MustHaveValueValidator(mustHaveValue: false);
            neither.Should().Throw<IncorrectElementDefinitionException>();

            Action onlyBlanks = () => _ = new MustHaveValueValidator(mustHaveValue: false, [" "]);
            onlyBlanks.Should().Throw<IncorrectElementDefinitionException>();
        }

        [TestMethod]
        [MustHaveValueValidatorData]
        public override void BasicValidatorTestcases(IAssertion assertion, PocoNode input, bool expectedResult, Issue? expectedIssue, string failureMessage)
            => base.BasicValidatorTestcases(assertion, input, expectedResult, expectedIssue, failureMessage);
    }
}
