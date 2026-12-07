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
using System.ComponentModel;
using System.Linq;
using System.Runtime.Serialization;

namespace Firely.Fhir.Validation
{
    /// <summary>
    /// The condition for an <c>exists</c> slicing discriminator: succeeds when the number of elements selected by the
    /// discriminator path is within the min/max of the slice's discriminator element.
    /// </summary>
    /// <remarks>Unlike <see cref="CardinalityValidator"/>, this validator also evaluates an empty selection (as a count of 0),
    /// so an absent element does not match a slice that requires it (min >= 1), and a present element does not match a slice that
    /// forbids it (max = 0). It is only used as the condition of a <see cref="SliceValidator.SliceCase"/>, so it does not
    /// produce standard Issue-based errors.</remarks>
    [DataContract]
    [EditorBrowsable(EditorBrowsableState.Never)]
#if NET8_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.Experimental(diagnosticId: "ExperimentalApi")]
#else
    [System.Obsolete("This function is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.")]
#endif
    public class ExistsDiscriminatorValidator : IGroupValidatable
    {
        /// <summary>
        /// The least number of selected elements for a match. If not set, there is no lower bound.
        /// </summary>
        [DataMember]
        public int? Min { get; private set; }

        /// <summary>
        /// The largest number of selected elements for a match. If not set, there is no upper bound.
        /// </summary>
        [DataMember]
        public int? Max { get; private set; }

        /// <summary>
        /// Defines a condition that matches when the number of selected elements is within <paramref name="min"/> and <paramref name="max"/>.
        /// </summary>
        public ExistsDiscriminatorValidator(int? min, int? max)
        {
            Min = min;
            Max = max;
        }

        /// <summary>
        /// Defines the condition from the min and max of the slice's discriminator element, where the optional maximum
        /// is either a number or an asterisk (for no maximum).
        /// </summary>
        /// <exception cref="IncorrectElementDefinitionException">The bounds are negative, <paramref name="max"/> is not a
        /// number or '*', or <paramref name="min"/> is larger than <paramref name="max"/>.</exception>
        public static ExistsDiscriminatorValidator FromMinMax(int? min, string? max)
        {
            var cardinality = CardinalityValidator.FromMinMax(min, max);
            return new ExistsDiscriminatorValidator(cardinality.Min, cardinality.Max);
        }

        /// <inheritdoc />
        ResultReport IGroupValidatable.Validate(IEnumerable<PocoNode> input, ValidationSettings vc, ValidationState s) =>
            validate(input.Count());

        /// <inheritdoc />
        ResultReport IValidatable.Validate(PocoNode input, ValidationSettings vc, ValidationState state) => validate(1);

        private ResultReport validate(int count) => inRange(count) ? ResultReport.SUCCESS : ResultReport.FAILURE;

        private bool inRange(int x) => (!Min.HasValue || x >= Min.Value) && (!Max.HasValue || x <= Max.Value);

        /// <inheritdoc />
        /// <remarks>Serialized like the <see cref="CardinalityValidator"/> it replaced, so the schema JSON of existing profiles is unchanged.</remarks>
        public JToken ToJson() => new JProperty("cardinality", $"{Min?.ToString() ?? "<-"}..{Max?.ToString() ?? "*"}");
    }
}
