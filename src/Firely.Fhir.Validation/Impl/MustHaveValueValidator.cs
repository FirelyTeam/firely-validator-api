/*
 * Copyright (c) 2026, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 *
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */

using Hl7.Fhir.ElementModel;
using Hl7.Fhir.Model;
using Hl7.Fhir.Support;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.Serialization;

namespace Firely.Fhir.Validation
{
    /// <summary>
    /// Asserts which extensions, if any, may stand in for the value of a primitive, as specified by
    /// <c>ElementDefinition.mustHaveValue</c> and <c>ElementDefinition.valueAlternatives</c>.
    /// </summary>
    /// <remarks>
    /// When <see cref="ValueAlternatives"/> is empty, the primitive must have a value (<c>mustHaveValue</c>):
    /// no extension may replace it. Otherwise, a primitive without a value must carry at least one of the
    /// listed extensions (<c>valueAlternatives</c>); other extensions may appear next to it. A primitive that
    /// has a value always passes, and the check does not apply to non-primitive instances.
    /// </remarks>
    [DataContract]
    [EditorBrowsable(EditorBrowsableState.Never)]
#if NET8_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.Experimental(diagnosticId: "ExperimentalApi")]
#else
    [System.Obsolete("This function is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.")]
#endif
    public class MustHaveValueValidator : BasicValidator
    {
        /// <summary>
        /// The canonical urls of the extensions that may appear in place of the primitive's value.
        /// Empty when no extension may replace the value.
        /// </summary>
        [DataMember]
        public string[] ValueAlternatives { get; private set; }

        /// <summary>
        /// Initializes a new MustHaveValueValidator.
        /// </summary>
        /// <param name="valueAlternatives">The canonical urls of the extensions that may appear in place of
        /// the primitive's value. Pass <c>null</c> or an empty list when the value cannot be replaced by an
        /// extension at all (<c>mustHaveValue</c>).</param>
        public MustHaveValueValidator(IEnumerable<string>? valueAlternatives = null)
        {
            ValueAlternatives = valueAlternatives?.ToArray() ?? [];
        }

        /// <summary>
        /// Whether the primitive must always have a value, i.e. no extension may replace it.
        /// </summary>
        public bool MustHaveValue => ValueAlternatives.Length == 0;

        /// <inheritdoc />
        protected override string Key => MustHaveValue ? "mustHaveValue" : "valueAlternatives";

        /// <inheritdoc />
        protected override object Value => MustHaveValue ? true : new JArray(ValueAlternatives);

        /// <inheritdoc />
        internal override ResultReport BasicValidate(PocoNode input, ValidationSettings vc, ValidationState s)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));

            if (input.Poco is not PrimitiveType primitive)
            {
                return vc.TraceResult(() =>
                    new TraceAssertion(input.GetLocation(),
                        $"Validation of {Key} for a non-primitive (type is {input.Poco.GetType()} here) always succeeds."));
            }

            // Both elements have no meaning when the value is present.
            if (primitive.JsonValue is not null) return ResultReport.SUCCESS;

            if (MustHaveValue)
            {
                return new IssueAssertion(Issue.CONTENT_ELEMENT_MUST_HAVE_VALUE_OR_CHILDREN,
                        "The primitive must have a value: the profile does not allow the value to be replaced by an extension (mustHaveValue).")
                    .AsResult(s, input, nameof(MustHaveValueValidator), this);
            }

            var alternatives = ValueAlternatives.Select(stripVersion).ToList();
            var present = primitive.Extension.Select(e => e.Url).Where(u => u is not null).Select(u => stripVersion(u!)).ToList();

            return present.Any(alternatives.Contains)
                ? ResultReport.SUCCESS
                : new IssueAssertion(Issue.CONTENT_ELEMENT_MUST_HAVE_VALUE_OR_CHILDREN,
                        $"The primitive has no value, and none of the extensions allowed to replace it (valueAlternatives: {string.Join(", ", ValueAlternatives)}) is present.")
                    .AsResult(s, input, nameof(MustHaveValueValidator), this);

            static string stripVersion(string url) => url.IndexOf('|') is var bar and >= 0 ? url[..bar] : url;
        }
    }
}
