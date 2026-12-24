/* 
 * Copyright (c) 2024, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 * 
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */

using Hl7.Fhir.ElementModel;
using Hl7.Fhir.FhirPath;
using Hl7.Fhir.Model;
using Hl7.FhirPath;
using Hl7.FhirPath.Expressions;
using Newtonsoft.Json.Linq;
using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.Serialization;

namespace Firely.Fhir.Validation
{

    /// <summary>
    /// Asserts another assertion on a subset of an instance given by a FhirPath expression. 
    /// Used internally only for discriminating the cases of a <see cref="SliceValidator"/>.
    /// </summary>
    [DataContract]
    [EditorBrowsable(EditorBrowsableState.Never)]
#if NET8_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.Experimental(diagnosticId: "ExperimentalApi")]
#else
    [System.Obsolete("This function is for evaluation purposes only and is subject to change or removal in future updates. Suppress this diagnostic to proceed.")]
#endif
    public class PathSelectorValidator : IValidatable, IAssertionContainer
    {
        /// <summary>
        /// The FhirPath statement used to select a value to validate.
        /// </summary>
        [DataMember]
        public string Path { get; private set; }

        /// <summary>
        /// The assertion to run on the value produced by evaluating the <see cref="Path" />
        /// </summary>
        [DataMember]
        public IAssertion Other { get; private set; }

        /// <summary>
        /// Constructs a validator given the FhirPath and an assertion to run.
        /// </summary>
        public PathSelectorValidator(string path, IAssertion other)
        {
            Path = path;
            Other = other;
        }

        /// <inheritdoc cref="IAssertionContainer.WithChildren(Func{AssertionStep, IAssertion, IAssertion})"/>
        /// <remarks>In practice a rewrite never reaches this validator, since it only occurs inside the
        /// discriminators of a <see cref="SliceValidator"/>, which are not visited.</remarks>
        IAssertion IAssertionContainer.WithChildren(Func<AssertionStep, IAssertion, IAssertion> rewrite)
        {
            var other = rewrite(AssertionStep.Member(), Other);
            return ReferenceEquals(other, Other) ? this : new PathSelectorValidator(Path, other);
        }

        /// <inheritdoc/>
        /// <remarks>Note that this validator is only used internally to represent the checks for
        /// the path-based discriminated cases in a <see cref="SliceValidator" />, so this validator
        /// does not produce standard Issue-based errors.</remarks>
        ResultReport IValidatable.Validate(PocoNode input, ValidationSettings vc, ValidationState state)
        {
            initializeFhirPathCache(vc, state);

#pragma warning disable CS0618 // Type or member is obsolete
            var selected = state.Global.FPCompilerCache!.Select(input.ToPocoNode(), Path).ToList();
#pragma warning restore CS0618 // Type or member is obsolete

            var selectedScopedNodes = selected;

            return selectedScopedNodes switch
            {
                // 0, 1 or more results are ok for group validatables. Even an empty result is valid for, say, cardinality constraints.
                // An empty result is passed as an empty list with a parent, since group validatables need that to determine the location.
                _ when Other is IGroupValidatable igv =>
                    igv.Validate(selectedScopedNodes.Count > 0 ? selectedScopedNodes : new PocoListNode([], input, Path), vc, state),

                // A non-group validatable cannot be used with 0 results.
                { Count: 0 } => new ResultReport(ValidationResult.Failure,
                        new TraceAssertion(input.GetLocation(), $"The FhirPath selector {Path} did not return any results.")),

                // 1 is ok for non group validatables
                { Count: 1 } => Other.ValidateMany(selectedScopedNodes, vc, state),

                // Otherwise we have too many results for a non-group validatable.
                _ => new ResultReport(ValidationResult.Failure,
                        new TraceAssertion(input.GetLocation(), $"The FhirPath selector {Path} returned too many ({selected.Count}) results."))
            };

            static void initializeFhirPathCache(ValidationSettings vc, ValidationState state)
            {
                if (state.Global.FPCompilerCache is null)
                {
                    // use the compiler from the context, or otherwise the compiler with the FHIR dialect
                    var compiler = vc.FhirPathCompiler ?? new FhirPathCompiler(new SymbolTable().AddStandardFP().AddFhirExtensions());
                    state.Global.FPCompilerCache = new FhirPathCompilerCache(compiler);
                }
            }
        }

        /// <inheritdoc/>
        public JToken ToJson()
        {
            var props = new JObject()
            {
                new JProperty("path", Path),
                new JProperty("assertion", new JObject(Other.ToJson()))

            };

            return new JProperty("pathSelector", props);
        }
    }
}
