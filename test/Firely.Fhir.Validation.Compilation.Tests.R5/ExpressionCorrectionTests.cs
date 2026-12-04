/*
 * Copyright (c) 2026, Firely (info@fire.ly) and contributors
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

namespace Firely.Fhir.Validation.Compilation.Tests
{
    /// <summary>
    /// The R5 core constraint exp-2 uses an unanchored pattern with the escape \_, which .NET rejects.
    /// The corrected constraint should be evaluable and should reject invalid names.
    /// </summary>
    public class ExpressionCorrectionTests
    {
        private static readonly IAsyncResourceResolver SOURCE = new CachedResolver(ZipSource.CreateValidationSource());

        private static OperationOutcome validate(string expressionName)
        {
            var activityDefinition = new ActivityDefinition
            {
                Status = PublicationStatus.Draft,
                DynamicValue =
                [
                    new ActivityDefinition.DynamicValueComponent
                    {
                        Path = "status",
                        Expression = new Expression { Name = expressionName, Language = "text/fhirpath", Expression_ = "'draft'" }
                    }
                ]
            };

            var validator = new Validator(SOURCE, new LocalTerminologyService(SOURCE));
            return validator.Validate(activityDefinition);
        }

        private static bool mentionsExp2(OperationOutcome outcome) =>
            outcome.Issue.Any(i => i.Details?.Text?.Contains("exp-2") == true || i.Diagnostics?.Contains("exp-2") == true);

        [Theory]
        [InlineData("total")]
        [InlineData("my_total")]
        [InlineData("a")]
        public void ValidExpressionNameShouldPassExp2(string name)
        {
            var outcome = validate(name);

            mentionsExp2(outcome).Should().BeFalse(outcome.ToString());
        }

        [Theory]
        [InlineData("1bad")]
        [InlineData("my-total")]
        [InlineData("_total")]
        public void InvalidExpressionNameShouldFailExp2(string name)
        {
            var outcome = validate(name);

            outcome.Success.Should().BeFalse(outcome.ToString());
            mentionsExp2(outcome).Should().BeTrue(outcome.ToString());
        }

        [Fact]
        public void Exp2ShouldBeCorrected()
        {
            var resolver = new StructureDefinitionCorrectionsResolver(SOURCE);
            var sd = (StructureDefinition)resolver.ResolveByCanonicalUri("http://hl7.org/fhir/StructureDefinition/Expression")!;

            foreach (var elements in new[] { sd.Snapshot!.Element, sd.Differential!.Element })
            {
                var exp2 = elements.Single(e => e.Path == "Expression").Constraint.Single(c => c.Key == "exp-2");
                exp2.Expression.Should().Be("name.hasValue() implies name.matches('^[A-Za-z][A-Za-z0-9_]{0,63}$')");
            }
        }
    }
}
