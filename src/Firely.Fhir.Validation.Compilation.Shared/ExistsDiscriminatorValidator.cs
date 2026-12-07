/* 
 * Copyright (c) 2024, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 * 
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */

using Hl7.Fhir.Model;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;

#pragma warning disable CS0618 // Type or member is obsolete

namespace Firely.Fhir.Validation.Compilation
{
    /// <summary>
    /// The condition for an <c>exists</c> slicing discriminator: succeeds when the number of elements selected by the
    /// discriminator path is within the min/max of the slice's discriminator element.
    /// </summary>
    /// <remarks>Unlike <see cref="CardinalityValidator"/>, this validator also evaluates an empty selection (as a count of 0),
    /// so an absent element does not match a slice that requires it (min >= 1), and a present element does not match a slice that
    /// forbids it (max = 0). It does not produce standard Issue-based errors, as it only decides which slice an instance belongs to.</remarks>
    internal class ExistsDiscriminatorValidator : IGroupValidatable
    {
        public int? Min { get; }

        public int? Max { get; }

        public ExistsDiscriminatorValidator(int? min, int? max)
        {
            Min = min;
            Max = max;
        }

        public static ExistsDiscriminatorValidator FromMinMax(int? min, string? max)
        {
            var cardinality = CardinalityValidator.FromMinMax(min, max);
            return new ExistsDiscriminatorValidator(cardinality.Min, cardinality.Max);
        }

        ResultReport IGroupValidatable.Validate(IEnumerable<PocoNode> input, ValidationSettings vc, ValidationState s) =>
            validate(input.Count());

        ResultReport IValidatable.Validate(PocoNode input, ValidationSettings vc, ValidationState state) => validate(1);

        private ResultReport validate(int count) => inRange(count) ? ResultReport.SUCCESS : ResultReport.FAILURE;

        private bool inRange(int x) => (!Min.HasValue || x >= Min.Value) && (!Max.HasValue || x <= Max.Value);

        // Serialized like the CardinalityValidator it replaces, so the schema JSON of existing profiles is unchanged.
        public JToken ToJson() => new JProperty("cardinality", $"{Min?.ToString() ?? "<-"}..{Max?.ToString() ?? "*"}");
    }
}
