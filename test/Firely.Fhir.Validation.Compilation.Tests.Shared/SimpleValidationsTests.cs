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
using Hl7.Fhir.Serialization;
using Hl7.Fhir.Support;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Xunit;

namespace Firely.Fhir.Validation.Compilation.Tests
{
    public class SimpleValidationsTests : IClassFixture<SchemaBuilderFixture>
    {
        internal SchemaBuilderFixture _fixture;

        public SimpleValidationsTests(SchemaBuilderFixture fixture) => _fixture = fixture;

        private static string bigString()
        {
            var sb = new StringBuilder(1024 * 1024);
            for (int i = 0; i < 1024; i++)
            {
                sb.Append('x');
            }

            var sub = sb.ToString();

            sb = new StringBuilder(1024 * 1024);
            for (int i = 0; i < 1024; i++)
            {
                sb.Append(sub);
            }
            sb.Append("more");
            return sb.ToString();
        }
        
        [Fact]
        public void ParametersPart_ValidatesFhirPathConstraints()
        {
            var p = new Parameters() 
            {
                Parameter = [ new () 
                {
                    Name = "Test",
                    Part = [ new()
                    {
                        Name = "Invalid"
                    } ]
                } ]
            };
            var schemaElement = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Parameters") ?? throw new InvalidOperationException();
            var json = schemaElement.ToJson();
            var res = schemaElement.Validate(p.ToPocoNode(), _fixture.NewValidationSettings());
            Debug.WriteLine(res.ToString());
            res.IsSuccessful.Should().BeFalse();
        }

        [Fact]
        public void ValidateDateWithNoValueAndExtension()
        {
            var date = new Date() { Extension = [new("http://hl7.org/fhir/StructureDefinition/patient-birthTime", new FhirDateTime("1974-12-25T14:35:45-05:00"))] }.ToPocoNode();

            var dateSchema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Date");

            var results = dateSchema!.Validate(date, _fixture.NewValidationSettings());

            results.Should().NotBeNull();
            results.IsSuccessful.Should().BeTrue("null value is allowed for date regex");
        }

        // STU3's data-absent-reason is defined with context type "datatype" and context "*" (any datatype); from R4 on
        // its context is the Element element. In every version it may replace the value of a primitive.
        [Fact]
        public void ValidateDataAbsentReasonInPlaceOfPrimitiveValue()
        {
            var patient = new Patient
            {
                BirthDateElement = new Date { Extension = [new("http://hl7.org/fhir/StructureDefinition/data-absent-reason", new Code("unknown"))] }
            };

            var schema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            results.IsSuccessful.Should().BeTrue(results.ToString());
        }

        [Fact]
        public void ValidatePatientWithNumericBirthDateReportsInvalidPrimitiveValue()
        {
            var patient = deserializeLeniently("""{"resourceType":"Patient","birthDate":1990}""");

            var schema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            results.IsSuccessful.Should().BeFalse();
            var error = results.Errors.Should().ContainSingle().Subject;
            error.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_INVALID_PRIMITIVE_VALUE.Code);
            error.Location.Should().Be("Patient.birthDate[0]");
        }

        [Theory]
        [InlineData("active", "\"true\"")]
        [InlineData("multipleBirthInteger", "\"2\"")]
        public void ValidatePatientWithStringLiteralForNonStringTypeReportsOnce(string element, string literal)
        {
            var patient = deserializeLeniently($$"""{"resourceType":"Patient","{{element}}":{{literal}}}""");

            var schema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            var error = results.Errors.Should().ContainSingle().Subject;
            error.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_INVALID_PRIMITIVE_VALUE.Code);
        }

        [Theory]
        [InlineData("""{"resourceType":"Patient","implicitRules":5}""", "PrimitiveLiteralTypeValidator")]
        [InlineData("""{"resourceType":"Patient","name":[{"family":1}]}""", "PrimitiveLiteralTypeValidator")]
        [InlineData("""{"resourceType":"Patient","name":[{"family":""}]}""", "FhirStringValidator")]
        public void ValidateStringAndUriLiteralsReportOnce(string json, string expectedSource)
        {
            var patient = deserializeLeniently(json);

            var schema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            results.ToOperationOutcome().Issue
                .Where(i => i.Severity == OperationOutcome.IssueSeverity.Error)
                .Select(i => i.GetExtensionValue<FhirString>("http://hl7.org/fhir/StructureDefinition/operationoutcome-issue-source")?.Value)
                .Should().ContainSingle().Which.Should().Be(expectedSource);
        }

#if !STU3
        // A non-string canonical literal used to throw from CanonicalValidator instead of being reported (issue #716).
        [Theory]
        [InlineData("""{"resourceType":"Library","status":"active","type":{"coding":[{"system":"http://terminology.hl7.org/CodeSystem/library-type","code":"logic-library"}]},"relatedArtifact":[{"type":"depends-on","resource":42}]}""", "Library")]
        [InlineData("""{"resourceType":"ActivityDefinition","status":"active","library":[42]}""", "ActivityDefinition")]
        public void ValidateNonStringCanonicalReportsLiteralTypeOnce(string json, string resourceType)
        {
            var resource = deserializeLeniently(json);

            var schema = _fixture.SchemaResolver.GetSchema($"http://hl7.org/fhir/StructureDefinition/{resourceType}");
            var results = schema!.Validate(resource.ToPocoNode(), _fixture.NewValidationSettings());

            var error = results.Errors.Should().ContainSingle().Subject;
            error.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_INVALID_PRIMITIVE_VALUE.Code);
            error.Message.Should().Contain("not the right type of literal for a canonical");
        }
#endif

        [Fact]
        public void ValidatePatientWithNumericActiveReportsLiteralTypeOnce()
        {
            var patient = deserializeLeniently("""{"resourceType":"Patient","active":1}""");

            var schema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            var error = results.Errors.Should().ContainSingle().Subject;
            error.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_INVALID_PRIMITIVE_VALUE.Code);
            error.Location.Should().Be("Patient.active[0]");
        }

        [Fact]
        public void ValidatePatientWithMalformedBooleanStringReportsOnce()
        {
            var patient = deserializeLeniently("""{"resourceType":"Patient","active":"yes"}""");

            var schema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            results.IsSuccessful.Should().BeFalse();

            var sources = results.ToOperationOutcome().Issue
                .Select(i => i.GetExtensionValue<FhirString>("http://hl7.org/fhir/StructureDefinition/operationoutcome-issue-source")?.Value)
                .ToList();
            sources.Should().ContainSingle().Which.Should().Be("PrimitiveLiteralTypeValidator");
        }

        [Theory]
        [InlineData("""{"resourceType":"Patient","active":1}""", "Patient.active[0]")]
        [InlineData("""{"resourceType":"Patient","birthDate":1990}""", "Patient.birthDate[0]")]
        [InlineData("""{"resourceType":"Patient","implicitRules":5}""", "Patient.implicitRules[0]")]
        [InlineData("""{"resourceType":"Patient","name":[{"family":1}]}""", "Patient.name[0].family[0]")]
        public void ValidateWrongLiteralTypeInExpandedPrimitiveReportsOnce(string json, string location)
        {
            var patient = deserializeLeniently(json);

            var schema = _fixture.SchemaResolver.GetSchema(TestProfileArtifactSource.EXPANDEDPRIMITIVES);
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            var error = results.Errors.Should().ContainSingle().Subject;
            error.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_INVALID_PRIMITIVE_VALUE.Code);
            error.Location.Should().Be(location);
        }

        // A number in a bound code or in Reference.reference used to throw from BindingValidator and ReferencedInstanceValidator (issue #721).
        [Theory]
        [InlineData("""{"resourceType":"Patient","gender":1}""", "Patient", "Patient.gender[0]")]
        [InlineData("""{"resourceType":"Observation","status":1,"code":{"text":"x"}}""", "Observation", "Observation.status[0]")]
        [InlineData("""{"resourceType":"Observation","status":"final","code":{"text":"x"},"subject":{"reference":5}}""", "Observation", "Observation.subject[0].reference[0]")]
        public void ValidateNonStringCodeOrReferenceReportsLiteralTypeOnce(string json, string resourceType, string location)
        {
            var resource = deserializeLeniently(json);

            var schema = _fixture.SchemaResolver.GetSchema($"http://hl7.org/fhir/StructureDefinition/{resourceType}");
            var results = schema!.Validate(resource.ToPocoNode(), _fixture.NewValidationSettings());

            var error = results.Errors.Should().ContainSingle().Subject;
            error.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_INVALID_PRIMITIVE_VALUE.Code);
            error.Location.Should().Be(location);
        }

        [Fact]
        public void ValidateNumericContainedIdDoesNotThrow()
        {
            // Used to throw from UniqueContainedIdValidator (issue #721).
            var patient = deserializeLeniently("""{"resourceType":"Patient","contained":[{"resourceType":"Organization","id":5,"name":"x"}]}""");

            var schema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            results.Errors.Should().ContainSingle(e => e.Location == "Patient.contained[0].id[0]")
                .Which.Message.Should().Contain("not the right type of literal");
        }

        private static Resource deserializeLeniently(string json)
        {
            var deserializer = new FhirJsonDeserializer(new DeserializerSettings().UsingMode(DeserializationMode.Ostrich));
            deserializer.TryDeserializeResource(json, out var resource, out _);
            return resource!;
        }

        [Fact]
        public void PatientHumanNameTooLong()
        {
            var poco = new Patient() { Name = new List<HumanName>() { new HumanName() { Family = bigString() } } };
            var patient = poco.ToPocoNode();

            var schemaElement = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");
            var results = schemaElement!.Validate(patient, _fixture.NewValidationSettings());

            results.Should().NotBeNull();
            results.IsSuccessful.Should().BeFalse("HumanName is invalid");

            var ia = results.Evidence.OfType<IssueAssertion>().Should().ContainSingle().Subject;
            ia.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_VALUE_TOO_LONG.Code);
            ia.Location.Should().Be("Patient.name[0].family[0]");
            ia.Message.Should().EndWith("' is too long (1048580 characters, maximum length is 1048576)");
        }

        [Fact]
        public void ElementIdTooLong()
        {
            var poco = new Patient() { Name = [new HumanName() { ElementId = bigString(), Family = "Visser" }] };

            var schemaElement = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient")!;
            var results = schemaElement.Validate(poco.ToPocoNode(), _fixture.NewValidationSettings());

            results.IsSuccessful.Should().BeFalse("the element id is over 1 MB");
            var ia = results.Evidence.OfType<IssueAssertion>().Should().ContainSingle().Subject;
            ia.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_VALUE_TOO_LONG.Code);
            ia.Location.Should().Be("Patient.name[0].id[0]");

            poco.Name[0].ElementId = bigString()[..(1024 * 1024)];
            schemaElement.Validate(poco.ToPocoNode(), _fixture.NewValidationSettings()).IsSuccessful.Should().BeTrue("an element id of 1 MB is allowed");
        }

        [Fact]
        public void HumanNameCorrect()
        {
            var poco = HumanName.ForFamily("Visser")
                .WithGiven("Marco")
                .WithGiven("Lourentius");
            poco.Use = HumanName.NameUse.Usual;
            var element = poco.ToPocoNode();

            var schemaElement = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/HumanName");
            var results = schemaElement!.Validate(element, _fixture.NewValidationSettings());
            results.Should().NotBeNull();
            results.IsSuccessful.Should().BeTrue("HumanName is valid");
        }

        [Fact]
        public void HumanNameTooLong()
        {
            var poco = HumanName.ForFamily(bigString())
                .WithGiven(bigString())
                .WithGiven("Maria");
            poco.Use = HumanName.NameUse.Usual;
            var element = poco.ToPocoNode();

            var schemaElement = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/HumanName");
            var results = schemaElement!.Validate(element, _fixture.NewValidationSettings());

            results.Should().NotBeNull();
            results.IsSuccessful.Should().BeFalse("HumanName is invalid: name too long");
        }

        [Fact]
        public void HumanNameEmptyValue()
        {
            var poco = new HumanName() { Family = "" };
            var element = poco.ToPocoNode();

            var schemaElement = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/HumanName");
            var results = schemaElement!.Validate(element, _fixture.NewValidationSettings());

            results.Should().NotBeNull();
            results.IsSuccessful.Should().BeFalse("HumanName is invalid, cannot be empty");
        }

        [Fact]
        public void TestEmptyHuman()
        {
            var poco = new HumanName();
            var element = poco.ToPocoNode();

            var schemaElement = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/HumanName");

            var results = schemaElement!.Validate(element, _fixture.NewValidationSettings());
            results.Should().NotBeNull();
            results.IsSuccessful.Should().BeFalse("HumanName is invalid, cannot be empty");
        }

        [Fact]
        public void TestInstance()
        {
            var instantSchema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/instant");

            var instantPoco = new Instant(DateTimeOffset.Now);

            var element = instantPoco.ToPocoNode();
            var results = instantSchema!.Validate(element, _fixture.NewValidationSettings());

            results.Should().NotBeNull();
            results.IsSuccessful.Should().BeTrue();
        }

        [Fact]
        public void ValidateMaxStringonFhirString()
        {
            var fhirString = new FhirString(bigString()).ToPocoNode();

            var stringSchema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/string");

            var results = stringSchema!.Validate(fhirString, _fixture.NewValidationSettings());

            results.Should().NotBeNull();
            results.IsSuccessful.Should().BeFalse("fhirString is not valid");
            results.Evidence.OfType<IssueAssertion>().Should().ContainSingle()
                .Which.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_VALUE_TOO_LONG.Code, "the value is too long, not empty");
        }

        /// <summary>
        /// Regression test for https://github.com/FirelyTeam/firely-net-sdk/issues/1563
        /// </summary>
        [Fact]
        public void ValidateNonBreakingWhitespaceInString()
        {
            var value = new FhirString("Non-breaking" + '\u00A0' + "space").ToPocoNode();
            var stringSchema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/string");
            var result = stringSchema!.Validate(value, _fixture.NewValidationSettings());
            Assert.True(result.IsSuccessful);
        }

        /// <summary>
        /// Regression test for https://github.com/FirelyTeam/firely-net-sdk/pull/1878
        /// </summary>
        [Fact]
        public void ValidateExtensionCardinality()
        {
            var patientSchema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Patient");

            var patient = new Patient();
            patient.AddExtension("http://hl7.org/fhir/StructureDefinition/patient-congregation", new FhirString("place1"));
            patient.AddExtension("http://hl7.org/fhir/StructureDefinition/patient-congregation", new FhirString("place2"));
            patient.AddExtension("http://hl7.org/fhir/StructureDefinition/patient-cadavericDonor", new FhirBoolean(true));
            var results = patientSchema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(false, because: "patient-congregation has cardinality of 0..1");

            patient.RemoveExtension("http://hl7.org/fhir/StructureDefinition/patient-congregation");
            results = patientSchema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(true, because: "extensions have the correct cardinality");

            patient.AddExtension("http://hl7.org/fhir/StructureDefinition/patient-disability", new CodeableConcept("system", "code1"));
            patient.AddExtension("http://hl7.org/fhir/StructureDefinition/patient-disability", new CodeableConcept("system", "code2"));
            patient.AddExtension("http://hl7.org/fhir/StructureDefinition/patient-disability", new CodeableConcept("system", "code3"));
            results = patientSchema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(true, because: "extensions have the correct cardinality");
        }

        [Fact]
        public void ValidateNarrativeInvariants()
        {
            var justWhiteSpace = new Narrative
            {
                Status = Narrative.NarrativeStatus.Additional,
                Div = " "
            };

            var invalidHtml = new Narrative
            {
                Status = Narrative.NarrativeStatus.Additional,
                Div = "<div xmlns=\"http://www.w3.org/1999/xhtml\"><script> document.getElementById(\"demo\").innerHTML = \"Hello JavaScript!\"; </script></div>"
            };

            var narrativeSchema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Narrative");

            var results = narrativeSchema!.Validate(justWhiteSpace.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(false, "Instance failed constraint txt-2 \"The narrative SHALL have some non-whitespace content\"");

            results = narrativeSchema!.Validate(invalidHtml.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(false, "The element 'div' in namespace 'http://www.w3.org/1999/xhtml' has invalid child element 'script' in namespace 'http://www.w3.org/1999/xhtml'. List of possible elements expected: 'p, h1, h2, h3, h4, h5, h6, div, ul, ol, dl, pre, hr, blockquote, address, table, a, br, span, bdo, map, img, tt, i, b, big, small, em, strong, dfn, code, q, samp, kbd, var, cite, abbr, acronym, sub, sup' in namespace 'http://www.w3.org/1999/xhtml'.");

        }
        
        #if STU3
        #else
        [Theory]
        [InlineData(TestProfileArtifactSource.PROFILEDEXTENSIONTYPEWITHCHILDREN)]
        [InlineData(TestProfileArtifactSource.PROFILEDEXTENSIONTYPEWITHSLICE)]
        public void ValidateProfiledRunsInvariants(string url)
        {
            var carePlan = new CarePlan()
            {
#if STU3
                Status = CarePlan.CarePlanStatus.Active,
#else
                Status = RequestStatus.Active,
#endif
                Intent = CarePlan.CarePlanIntent.Plan,
                Subject = new ResourceReference("Patient/example"),
                Extension = [ new(url, new Period(new("2017-06-02"), new("2017-06-01")))]
            };
            
            var schema = _fixture.SchemaResolver.GetSchema(Canonical.ForCoreType(carePlan.TypeName))!;
            var result = schema.Validate(carePlan.ToTypedElement(), _fixture.NewValidationSettings());
            var oo = result.ToOperationOutcome();
            oo.Success.Should().Be(false);
            oo.Issue[0].Details!.Text.Should().Contain("Instance failed constraint per-1");
        }
        #endif

        [Theory]
        [InlineData("other-patient", "other-patient", false)]
        [InlineData("one", "two", true)]
        [InlineData(null, null, true)]
        public void ContainedResourcesShouldHaveUniqueIds(string? id1, string? id2, bool valid)
        {
            // See https://github.com/FirelyTeam/firely-validator-api/issues/675
            var patient = new Patient
            {
                Id = "patient-with-contained",
                Contained =
                [
                    new Patient { Id = id1, Gender = AdministrativeGender.Male },
                    new Patient { Id = id2, Gender = AdministrativeGender.Female }
                ],
                Link = id1 is null ? [] :
                [
                    new Patient.LinkComponent
                    {
                        Other = new ResourceReference("#" + id1),
                        Type = Patient.LinkType.ReplacedBy
                    }
                ]
            };

            var schema = _fixture.SchemaResolver.GetSchema(Canonical.ForCoreType(patient.TypeName))!;
            var result = schema.Validate(patient.ToTypedElement(), _fixture.NewValidationSettings());
            var oo = result.ToOperationOutcome();

            var duplicateIssues = oo.Issue.FindAll(i => i.Details?.Text != null && i.Details.Text.Contains("is not unique"));
            if (valid)
                duplicateIssues.Should().BeEmpty();
            else
            {
                oo.Success.Should().BeFalse();
                duplicateIssues.Should().ContainSingle();
            }
        }

        [Theory]
        [InlineData(TestProfileArtifactSource.PROFILEDPERIODCHILDREN)]
        [InlineData(TestProfileArtifactSource.PROFILEDPERIODCHILDRENWITHINVARIANT)]
        public void ValidateRootInvariantsOfDatatypeWhoseChildrenAreProfiled(string url)
        {
            // Coverage.period is not a choice element and not sliced, but the profile walks into it.
            // The root invariants of Period (per-1) must still be evaluated (issue 567).
            // Other required elements are deliberately left out: only the presence of per-1 is asserted.
            var coverage = new Coverage()
            {
                Meta = new Meta { Profile = [ url ] },
                Period = new Period(new("2017-06-02"), new("2017-06-01"))
            };

            var schema = _fixture.SchemaResolver.GetSchema(url)!;
            var result = schema.Validate(coverage.ToTypedElement(), _fixture.NewValidationSettings());
            var oo = result.ToOperationOutcome();
            oo.Success.Should().Be(false);
            oo.Issue.Exists(i => i.Details?.Text != null && i.Details.Text.Contains("per-1")).Should().BeTrue($"the Period root invariant per-1 must be reported for {url}");
        }

        [Fact]
        public void ValidateUriStringsInExtension()
        {
            var dummy = new FhirBoolean(true);
            var extInvalid = new Extension { Url = "urn:oid:4.4.5", Value = new FhirBoolean(true)};
            var extValid = new Extension { Url = "http://example.org/ext", Value = new FhirBoolean(true)};
            
            var extSchema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/Extension");
            var schema = new ChildrenValidator(false, ("extension", extSchema!));
            
            dummy.Extension.Add(extInvalid);
            var results = schema.Validate(dummy.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(false, "The extension URL is invalid");
            
            dummy.Extension.Remove(extInvalid);
            dummy.Extension.Add(extValid);
            results = schema.Validate(dummy.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(true, "The extension URL is valid");
        }

        [Fact]
        public void ValidateUriStringsInDataType()
        {
            var uriInvalid = new FhirUri("urn:oid:4.4.5");
            var uriValid = new FhirUri("http://example.org/ext");
            
            var uriSchema = _fixture.SchemaResolver.GetSchema("http://hl7.org/fhir/StructureDefinition/uri");
            
            var results = uriSchema!.Validate(uriInvalid.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(false, "The URI is invalid");
            
            results = uriSchema!.Validate(uriValid.ToPocoNode(), _fixture.NewValidationSettings());
            results.IsSuccessful.Should().Be(true, "The URI is valid");
        }
        
        [Fact]
        public void OperationOutcome_IncludesProfileAuthorityExtension()
        {
            var p = new Patient()
            {
                Meta = new() { Profile = new[] { TestProfileArtifactSource.PATIENTWITHPROFILEDREFS } },
                Deceased = new FhirString("wrong")
            };
            var schema = _fixture.SchemaResolver.GetSchema(Canonical.ForCoreType("Resource"))!;
            var result = schema.Validate(p.ToTypedElement(), _fixture.NewValidationSettings());
            var oo = result.ToOperationOutcome();
            oo.Success.Should().BeFalse();
            oo.Issue[0].GetExtensionValue<FhirUri>("http://hl7.org/fhir/StructureDefinition/operationoutcome-authority")
                .Should().BeEquivalentTo(new FhirUri(TestProfileArtifactSource.PATIENTWITHPROFILEDREFS));
        }

        [Fact]
        public void OperationOutcome_FromTypedElement_IncludesLineNumberExtensions()
        {
            var json = """
                       {
                         "resourceType": "Patient",
                         "gender": "alien"
                       }
                       """;
            var typedElement = FhirJsonNode.Parse(json).ToTypedElement(ModelInfo.ModelInspector);
            validateLineNumberExtension(typedElement, 3, 19, "BindingValidator");
        }

        [Fact]
        public void OperationOutcome_FromPoco_IncludesLineNumberExtensions()
        {
            var json = """
                       {
                         "resourceType": "Patient",
                         "gender": "alien"
                       }
                       """;
            new FhirJsonDeserializer(new () { AnnotateLineInfo = true })
                .TryDeserializeResource(json, out var resource, out _);
            var typedElement = resource!.ToTypedElement();
            validateLineNumberExtension(typedElement, 3, 20, "BindingValidator");
        }

        private void validateLineNumberExtension(ITypedElement typedElement, int line, int column, string? source)
        {
            var schema = _fixture.SchemaResolver.GetSchema(Canonical.ForCoreType("Resource"))!;
            var result = schema.Validate(typedElement, _fixture.NewValidationSettings());
            var oo = result.ToOperationOutcome();
            oo.Success.Should().BeFalse();
            oo.Issue[0].GetExtensionValue<Integer>("http://hl7.org/fhir/StructureDefinition/operationoutcome-issue-line")
                .Should().BeEquivalentTo(new Integer(line));
            oo.Issue[0].GetExtensionValue<Integer>("http://hl7.org/fhir/StructureDefinition/operationoutcome-issue-col")
                .Should().BeEquivalentTo(new Integer(column));
            oo.Issue[0].GetExtensionValue<FhirString>("http://hl7.org/fhir/StructureDefinition/operationoutcome-issue-source")
                .Should().BeEquivalentTo(new FhirString(source));
        }


        /// <summary>
        /// Regression test for https://github.com/FirelyTeam/firely-validator-api/issues/631
        /// </summary>
        [Fact]
        public void SliceWithMaxOne_AllowsRepeatingChildElements()
        {
            var schema = _fixture.SchemaResolver.GetSchema(TestProfileArtifactSource.SLICEWITHREPEATINGCHILDREN)
                         ?? throw new InvalidOperationException("Profile not found");

            // ONE address (type="both") with TWO line elements — street name on line[0],
            // house number on line[1], each carrying its extension.
            // Slice cardinality max=1 is satisfied (one matching address instance).
            // address.line cardinality max=2 is satisfied (two line elements).
            // This MUST pass — the v3.1.0 bug causes it to fail.
            var streetExt = new Extension(
                "http://hl7.org/fhir/StructureDefinition/iso21090-ADXP-streetName",
                new FhirString("Example Street"));
            var houseExt = new Extension(
                "http://hl7.org/fhir/StructureDefinition/iso21090-ADXP-houseNumber",
                new FhirString("42"));

            var streetLine = new FhirString("Example Street");
            streetLine.Extension.Add(streetExt);

            var houseLine = new FhirString("42");
            houseLine.Extension.Add(houseExt);

            var patient = new Patient
            {
                Address =
                [
                    new Address
                    {
                        Type = Address.AddressType.Both,
                        LineElement = [streetLine, houseLine],
                        City = "Testtown",
                        PostalCode = "12345"
                    }
                ]
            };

            var result = schema.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());
            result.IsSuccessful.Should().BeTrue(
                "one matching address with two line elements is valid: " +
                "slice max=1 limits the number of matching address instances, not the child line count");
        }

        /// <summary>
        /// Regression test for https://github.com/FirelyTeam/firely-validator-api/issues/631
        /// </summary>
        [Fact]
        public void SliceWithMaxOne_RejectsMultipleMatchingSliceInstances()
        {
            var schema = _fixture.SchemaResolver.GetSchema(TestProfileArtifactSource.SLICEWITHREPEATINGCHILDREN)
                         ?? throw new InvalidOperationException("Profile not found");

            // TWO addresses both with type="both" → two instances matching the StreetAddress slice → violates max=1.
            var patient = new Patient
            {
                Address =
                [
                    new Address { Type = Address.AddressType.Both, Line = ["Example Street 1"] },
                    new Address { Type = Address.AddressType.Both, Line = ["Other Avenue 2"] }
                ]
            };

            var result = schema.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());
            result.IsSuccessful.Should().BeFalse(
                "two addresses both matching the StreetAddress slice violates the slice max=1 cardinality");
        }

        private const string ALLOWED_EXTENSION = TestProfileArtifactSource.MUSTHAVEVALUE_ALTERNATIVE;
        private const string OTHER_EXTENSION = "http://example.org/fhir/StructureDefinition/other";

        private static T replacedBy<T>(T primitive, string extensionUrl) where T : PrimitiveType
        {
            primitive.Extension.Add(new(extensionUrl, new Code("unknown")));
            return primitive;
        }

        public static TheoryData<string, Patient, string?> MustHaveValueCases() => new()
        {
            { "values present",
                new Patient
                {
                    Active = true, BirthDate = "1974-12-25", Deceased = new FhirBoolean(false),
                    Name = [new HumanName { Given = ["Alex", "Sam"] }]
                }, null },
            { "no constrained elements at all", new Patient(), null },
            { "birthDate value replaced by an extension",
                new Patient { BirthDateElement = replacedBy(new Date(), ALLOWED_EXTENSION) }, "Patient.birthDate[0]" },
            { "repeating name.given: the second value replaced by an extension",
                new Patient { Name = [new HumanName { GivenElement = [new FhirString("Alex"), replacedBy(new FhirString(), ALLOWED_EXTENSION)] }] },
                "Patient.name[0].given[1]" },
            { "choice deceased[x]: a boolean value replaced by an extension",
                new Patient { Deceased = replacedBy(new FhirBoolean(), ALLOWED_EXTENSION) }, "Patient.deceased[0]" },
            { "active value replaced by the allowed extension",
                new Patient { ActiveElement = replacedBy(new FhirBoolean(), ALLOWED_EXTENSION) }, null },
            { "active value replaced by the allowed extension, next to another extension",
                new Patient { ActiveElement = replacedBy(replacedBy(new FhirBoolean(), OTHER_EXTENSION), ALLOWED_EXTENSION) }, null },
            { "active value replaced by another extension",
                new Patient { ActiveElement = replacedBy(new FhirBoolean(), OTHER_EXTENSION) }, "Patient.active[0]" },
        };

        [Theory]
        [MemberData(nameof(MustHaveValueCases))]
        public void ValidateMustHaveValueAndValueAlternatives(string because, Patient patient, string? errorLocation)
            => validateMustHaveValue(TestProfileArtifactSource.MUSTHAVEVALUE, because, patient, errorLocation);

        [Theory]
        [MemberData(nameof(MustHaveValueCases))]
        public void ValidateMustHaveValueAndValueAlternativesInheritedByDerivedProfile(string because, Patient patient, string? errorLocation)
            => validateMustHaveValue(TestProfileArtifactSource.MUSTHAVEVALUEDERIVED, because, patient, errorLocation);

#if R5
        [Theory]
        [MemberData(nameof(MustHaveValueCases))]
        public void ValidateNativeMustHaveValueAndValueAlternatives(string because, Patient patient, string? errorLocation)
            => validateMustHaveValue(TestProfileArtifactSource.MUSTHAVEVALUENATIVE, because, patient, errorLocation);
#endif

        [Fact]
        public void Ref1OnReferenceWithoutValueReportsTheMissingValue()
        {
            var reference = new FhirString();
            reference.AddExtension("http://hl7.org/fhir/StructureDefinition/data-absent-reason", new Code("unknown"));
            var patient = new Patient { ManagingOrganization = new ResourceReference { ReferenceElement = reference } };

            var schema = _fixture.SchemaResolver.GetSchema(Canonical.ForCoreType("Patient"))!;
            var outcome = schema.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings()).CleanUp().ToOperationOutcome();

            outcome.Issue.Select(i => i.Details!.Text).Should().ContainSingle(text => text!.Contains("ref-1"))
                .Which.Should().Contain("'reference' is present but has no value");
        }

        private void validateMustHaveValue(string profile, string because, Patient patient, string? errorLocation)
        {
            var schema = _fixture.SchemaResolver.GetSchema(profile);
            var results = schema!.Validate(patient.ToPocoNode(), _fixture.NewValidationSettings());

            if (errorLocation is null)
            {
                results.IsSuccessful.Should().BeTrue(because);
            }
            else
            {
                var error = results.Errors.Should().ContainSingle(because).Subject;
                error.IssueNumber.Should().Be(Issue.CONTENT_ELEMENT_MUST_HAVE_VALUE_OR_CHILDREN.Code);
                error.Location.Should().Be(errorLocation);
            }
        }
    }
}
