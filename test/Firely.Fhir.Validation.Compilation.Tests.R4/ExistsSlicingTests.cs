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
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Firely.Fhir.Validation.Tests
{
    /// <summary>
    /// Slicing on the existence of an element: a slice that requires the discriminator element (min >= 1) must not
    /// match an element that lacks it, whatever the order in which the slices are declared.
    /// </summary>
    public class ExistsSlicingTests
    {
        private const string PROFILE_URL = "http://example.org/fhir/StructureDefinition/careplan-exists";

        private static StructureDefinition profile(bool prescriptionFirst)
        {
            var intro = new ElementDefinition("CarePlan.activity")
            {
                ElementId = "CarePlan.activity",
                Slicing = new ElementDefinition.SlicingComponent
                {
                    Rules = ElementDefinition.SlicingRules.Open,
                    Discriminator = [new() { Type = ElementDefinition.DiscriminatorType.Exists, Path = "reference" }]
                }
            };

            // A 'prescription' activity must have a reference (1..1), a 'schedule' activity must have no reference but a detail
            ElementDefinition[] prescription =
            [
                new("CarePlan.activity") { ElementId = "CarePlan.activity:prescription", SliceName = "prescription", Min = 1, Max = "1" },
                new("CarePlan.activity.reference") { ElementId = "CarePlan.activity:prescription.reference", Min = 1 }
            ];
            ElementDefinition[] schedule =
            [
                new("CarePlan.activity") { ElementId = "CarePlan.activity:schedule", SliceName = "schedule", Min = 0, Max = "1" },
                new("CarePlan.activity.reference") { ElementId = "CarePlan.activity:schedule.reference", Max = "0" },
                new("CarePlan.activity.detail") { ElementId = "CarePlan.activity:schedule.detail", Min = 1 }
            ];

            return new StructureDefinition
            {
                Url = PROFILE_URL,
                Name = "CarePlanExists",
                Status = PublicationStatus.Draft,
                FhirVersion = FHIRVersion.N4_0_1,
                Kind = StructureDefinition.StructureDefinitionKind.Resource,
                Abstract = false,
                Type = "CarePlan",
                BaseDefinition = "http://hl7.org/fhir/StructureDefinition/CarePlan",
                Derivation = StructureDefinition.TypeDerivationRule.Constraint,
                Differential = new StructureDefinition.DifferentialComponent
                {
                    Element = new[] { intro }.Concat(prescriptionFirst ? prescription.Concat(schedule) : schedule.Concat(prescription)).ToList()
                }
            };
        }

        private static CarePlan.ActivityComponent prescriptionActivity() => new() { Reference = new ResourceReference { Display = "Prescription" } };

        private static CarePlan.ActivityComponent scheduleActivity() => new() { Detail = new CarePlan.DetailComponent { Status = CarePlan.CarePlanActivityStatus.Scheduled } };

        private static CarePlan carePlan(params CarePlan.ActivityComponent[] activities) => new()
        {
            Status = RequestStatus.Active,
            Intent = CarePlan.CarePlanIntent.Plan,
            Subject = new ResourceReference { Display = "Example patient" },
            Activity = activities.ToList()
        };

        // Building the snapshots of the core resources is slow, so a validator is created once per slice order.
        private static readonly Dictionary<bool, Validator> VALIDATORS = new[] { true, false }.ToDictionary(first => first, first =>
        {
            var source = new SnapshotSource(new MultiResolver(new InMemoryProfileResolver(profile(first)), ZipSource.CreateValidationSource()));
            return new Validator(source.AsAsync(), new LocalTerminologyService(source.AsAsync()));
        });

        private static IEnumerable<string> errors(bool prescriptionFirst, CarePlan instance) =>
            VALIDATORS[prescriptionFirst].Validate(instance, PROFILE_URL).Issue
                .Where(i => i.Severity is OperationOutcome.IssueSeverity.Error or OperationOutcome.IssueSeverity.Fatal)
                .Select(i => i.Details?.Text ?? i.Diagnostics ?? "").ToList();

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PrescriptionAndScheduleAreValidInAnyOrder(bool prescriptionFirst)
        {
            errors(prescriptionFirst, carePlan(prescriptionActivity(), scheduleActivity())).Should().BeEmpty();
            errors(prescriptionFirst, carePlan(scheduleActivity(), prescriptionActivity())).Should().BeEmpty();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ActivityWithoutReferenceDoesNotMatchTheSliceThatRequiresIt(bool prescriptionFirst)
        {
            var result = errors(prescriptionFirst, carePlan(scheduleActivity())).ToList();

            result.Should().ContainSingle().Which.Should().Contain("No elements matched required slice: 'activity:prescription'");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TooManySchedulesAreReportedForTheScheduleSlice(bool prescriptionFirst)
        {
            var result = errors(prescriptionFirst, carePlan(scheduleActivity(), scheduleActivity())).ToList();

            result.Should().Contain(e => e.Contains("No elements matched required slice: 'activity:prescription'"));
            result.Should().Contain(e => e.Contains("Instance count at element 'activity' is 2") && e.Contains("0..1") && e.Contains("slice schedule"));
            result.Should().NotContain(e => e.Contains("slice prescription"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ScheduleWithoutDetailIsReportedForTheScheduleSlice(bool prescriptionFirst)
        {
            var noDetail = new CarePlan.ActivityComponent { Progress = [new Annotation { Text = new Markdown("no detail") }] };

            var result = errors(prescriptionFirst, carePlan(prescriptionActivity(), noDetail)).ToList();

            result.Should().ContainSingle().Which.Should().Contain("'detail'").And.Contain("slice schedule");
        }
    }
}
