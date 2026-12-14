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
    /// When <see cref="MustHaveValue"/> is set, no extension may replace the primitive's value. Otherwise,
    /// a primitive without a value must carry at least one of the extensions in <see cref="ValueAlternatives"/>;
    /// other extensions may appear next to it. A primitive that has a value always passes, and the check does
    /// not apply to non-primitive instances.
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
        /// Whether the primitive must always have a value, i.e. no extension may replace it (<c>mustHaveValue</c>).
        /// </summary>
        [DataMember]
        public bool MustHaveValue { get; private set; }

        /// <summary>
        /// The canonical urls (without version) of the extensions that may appear in place of the primitive's
        /// value (<c>valueAlternatives</c>). Empty when <see cref="MustHaveValue"/> is set.
        /// </summary>
        [DataMember]
        public IReadOnlyList<string> ValueAlternatives { get; private set; }

        /// <summary>
        /// Initializes a new MustHaveValueValidator.
        /// </summary>
        /// <param name="mustHaveValue">Whether no extension may replace the primitive's value (<c>mustHaveValue</c>).</param>
        /// <param name="valueAlternatives">The canonical urls of the extensions that may appear in place of the
        /// primitive's value (<c>valueAlternatives</c>). Required when <paramref name="mustHaveValue"/> is false,
        /// and not allowed when it is true (eld-28). A version (<c>|x.y.z</c>) is ignored: an instance's
        /// <c>Extension.url</c> carries none, so the extension is matched by its url only.</param>
        /// <exception cref="IncorrectElementDefinitionException">When both or neither of the two are given.</exception>
        public MustHaveValueValidator(bool mustHaveValue, IEnumerable<string>? valueAlternatives = null)
        {
            var alternatives = (valueAlternatives ?? [])
                .Where(url => !string.IsNullOrWhiteSpace(url))
                .Select(stripVersion)
                .Distinct()
                .ToArray();

            if (mustHaveValue && alternatives.Length > 0)
                throw new IncorrectElementDefinitionException("mustHaveValue and valueAlternatives cannot both be given (eld-28).");
            if (!mustHaveValue && alternatives.Length == 0)
                throw new IncorrectElementDefinitionException($"{nameof(valueAlternatives)}: at least one extension url is required when {nameof(mustHaveValue)} is false.");

            MustHaveValue = mustHaveValue;
            ValueAlternatives = alternatives;

            static string stripVersion(string url) => url.IndexOf('|') is var bar and >= 0 ? url[..bar] : url;
        }

        /// <inheritdoc />
        protected override string Key => MustHaveValue ? "mustHaveValue" : "valueAlternatives";

        /// <inheritdoc />
        protected override object Value => MustHaveValue ? true : new JArray(ValueAlternatives.ToArray());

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

            // Read the url through JsonValue: on a leniently parsed instance it may hold an invalid (non-string) value.
            foreach (var extension in primitive.Extension)
            {
                if (extension.UrlElement?.JsonValue is string url && ValueAlternatives.Contains(url)) return ResultReport.SUCCESS;
            }

            return new IssueAssertion(Issue.CONTENT_ELEMENT_MUST_HAVE_VALUE_OR_CHILDREN,
                    $"The primitive has no value, and none of the extensions allowed to replace it (valueAlternatives: {string.Join(", ", ValueAlternatives)}) is present.")
                .AsResult(s, input, nameof(MustHaveValueValidator), this);
        }
    }
}
