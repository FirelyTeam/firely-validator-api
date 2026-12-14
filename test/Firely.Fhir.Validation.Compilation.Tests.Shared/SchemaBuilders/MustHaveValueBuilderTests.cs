/*
 * Copyright (c) 2026, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 *
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */
using FluentAssertions;
using Hl7.Fhir.Model;
using Hl7.Fhir.Specification.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Collections.Generic;
using System.Linq;

namespace Firely.Fhir.Validation.Compilation.Tests
{
    [TestClass]
    public class MustHaveValueBuilderTests
    {
        private const string DAR = "http://hl7.org/fhir/StructureDefinition/data-absent-reason";
        private const string NULL_FLAVOR = "http://hl7.org/fhir/StructureDefinition/iso21090-nullFlavor";

        private readonly MustHaveValueBuilder _sut = new();

        private IEnumerable<IAssertion> build(ElementDefinition def, ElementConversionMode mode = ElementConversionMode.Full)
        {
            var nav = new ElementDefinitionNavigator(new List<ElementDefinition> { def });
            nav.MoveToFirstChild();
            return _sut.Build(nav, mode).ToList();
        }

        private static ElementDefinition withMustHaveValueExtension(bool value)
        {
            var def = new ElementDefinition("Patient.birthDate");
            def.SetExtension(MustHaveValueBuilder.MUST_HAVE_VALUE_EXTENSION, new FhirBoolean(value));
            return def;
        }

        private static ElementDefinition withValueAlternativesExtensions(params string[] urls)
        {
            var def = new ElementDefinition("Patient.birthDate");
            foreach (var url in urls)
#if STU3
                def.AddExtension(MustHaveValueBuilder.VALUE_ALTERNATIVES_EXTENSION, new FhirUri(url));
#else
                def.AddExtension(MustHaveValueBuilder.VALUE_ALTERNATIVES_EXTENSION, new Hl7.Fhir.Model.Canonical(url));
#endif
            return def;
        }

        [TestMethod]
        public void NothingWithoutMustHaveValueOrValueAlternatives()
        {
            build(new ElementDefinition("Patient.birthDate")).Should().BeEmpty();
            build(withMustHaveValueExtension(false)).Should().BeEmpty();
        }

        [TestMethod]
        public void NothingForContentReferences()
        {
            build(withMustHaveValueExtension(true), ElementConversionMode.ContentReference).Should().BeEmpty();
        }

        [TestMethod]
        public void MustHaveValueFromCrossVersionExtension()
        {
            build(withMustHaveValueExtension(true)).Should().ContainSingle()
                .Which.Should().BeOfType<MustHaveValueValidator>()
                .Which.MustHaveValue.Should().BeTrue();
        }

        [TestMethod]
        public void ValueAlternativesFromCrossVersionExtensions()
        {
            build(withValueAlternativesExtensions(DAR, NULL_FLAVOR)).Should().ContainSingle()
                .Which.Should().BeOfType<MustHaveValueValidator>()
                .Which.ValueAlternatives.Should().Equal(DAR, NULL_FLAVOR);
        }

        [TestMethod]
        public void ValueAlternativesOfAnotherTypeAreIgnored()
        {
            var def = new ElementDefinition("Patient.birthDate");
            def.AddExtension(MustHaveValueBuilder.VALUE_ALTERNATIVES_EXTENSION, new FhirString(DAR));

            build(def).Should().BeEmpty();
        }

        [TestMethod]
        public void InvalidPrimitiveValuesAreIgnoredInsteadOfThrowing()
        {
            // A leniently parsed profile can carry a value of the wrong type in JsonValue.
            var def = new ElementDefinition("Patient.birthDate");
#if STU3
            def.AddExtension(MustHaveValueBuilder.VALUE_ALTERNATIVES_EXTENSION, new FhirUri { JsonValue = 42 });
#else
            def.AddExtension(MustHaveValueBuilder.VALUE_ALTERNATIVES_EXTENSION, new Hl7.Fhir.Model.Canonical { JsonValue = 42 });
#endif
            def.AddExtension(MustHaveValueBuilder.MUST_HAVE_VALUE_EXTENSION, new FhirBoolean { JsonValue = "yes" });
            def.Extension.Add(new Extension { UrlElement = new FhirUri { JsonValue = 42 } });
#if !STU3
            def.MustHaveValueElement = new FhirBoolean { JsonValue = "yes" };
            def.ValueAlternativesElement = [new Hl7.Fhir.Model.Canonical { JsonValue = 42 }];
#endif

            build(def).Should().BeEmpty();
        }

        [TestMethod]
        public void MustHaveValueWinsOverValueAlternatives()
        {
            // Forbidden by eld-28, but should it happen, the stricter rule applies.
            var def = withValueAlternativesExtensions(DAR);
            def.SetExtension(MustHaveValueBuilder.MUST_HAVE_VALUE_EXTENSION, new FhirBoolean(true));

            build(def).Should().ContainSingle()
                .Which.Should().BeOfType<MustHaveValueValidator>()
                .Which.MustHaveValue.Should().BeTrue();
        }

#if !STU3
        [TestMethod]
        public void MustHaveValueFromElement()
        {
            build(new ElementDefinition("Patient.birthDate") { MustHaveValue = true }).Should().ContainSingle()
                .Which.Should().BeOfType<MustHaveValueValidator>()
                .Which.MustHaveValue.Should().BeTrue();
        }

        [TestMethod]
        public void ValueAlternativesFromElementAndExtensionsAreCombined()
        {
            var def = withValueAlternativesExtensions(NULL_FLAVOR, DAR);
            def.ValueAlternatives = [DAR];

            build(def).Should().ContainSingle()
                .Which.Should().BeOfType<MustHaveValueValidator>()
                .Which.ValueAlternatives.Should().Equal(DAR, NULL_FLAVOR);
        }
#endif
    }
}
