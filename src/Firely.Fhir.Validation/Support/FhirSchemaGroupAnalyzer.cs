/* 
 * Copyright (c) 2024, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 * 
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */

using Hl7.Fhir.Model;
using Hl7.Fhir.Support;
using System;
using System.Collections.Generic;
using System.Linq;

#pragma warning disable CS0618 // Type or member is obsolete
namespace Firely.Fhir.Validation
{

    /// <summary>
    /// This class has utility functions to process type information and profiles to validate against, and 
    /// analyzes their consistency. 
    /// </summary>
    /// <remarks>This class is highly dependent on the presence of the FHIR-specific <see cref="StructureDefinitionInformation"/>
    /// in ElementSchema, so it will only work for <see cref="FhirSchema"/> types that are derived from FHIR StructureDefinitions.</remarks>
    internal static class FhirSchemaGroupAnalyzer
    {
        /// <summary>
        /// The result of resolving a schema: either a schema, or a <see cref="ResultReport"/> detailing the failure.
        /// </summary>
        public record SchemaFetchResult(ElementSchema? Schema, ResultReport? Error, Canonical Canonical)
        {
            /// <summary>
            /// Indicates whether fetching the schema by canonical has succeeded.
            /// </summary>
            public bool Success => Schema is not null;
        }

        /// <summary>
        /// Tries to resolve a set of canonicals, reporting on the outcome. 
        /// </summary>
        public static IReadOnlyCollection<SchemaFetchResult> FetchSchemas(IElementSchemaResolver resolver, ValidationState state, string location, params Canonical[] canonicals) =>
            canonicals.Select(schema => FetchSchema(resolver, state, schema, location)).ToArray();

        /// <summary>
        /// Tries to resolve a canonical, reporting on the outcome. 
        /// </summary>
        public static SchemaFetchResult FetchSchema(IElementSchemaResolver resolver, ValidationState state, Canonical canonical, string location) =>
            FetchSchema(resolver, state, canonical, () => location);

        /// <inheritdoc cref="FetchSchema(IElementSchemaResolver, ValidationState, Canonical, string)"/>
        /// <remarks>The location is only computed when an error is reported.</remarks>
        public static SchemaFetchResult FetchSchema(IElementSchemaResolver resolver, ValidationState state, Canonical canonical, Func<string> getLocation)
        {
            ResultReport makeUnresolvableError(string message) => new(ValidationResult.Undecided,
                new IssueAssertion(Issue.UNAVAILABLE_REFERENCED_PROFILE, message).asResult(getLocation(), state.Location.DefinitionPath).Evidence);
            
            var (coreSchema, version, anchor) = canonical;

            if (coreSchema is null)
                return new(null, makeUnresolvableError($"Resolving to local anchors is unsupported: '{canonical}'."), canonical);

            string details = "";
            ElementSchema? resolve(Canonical c)
            {
                try
                {
                    return resolver.GetSchema(c);
                }
                catch (SchemaResolutionFailedException e)
                {
                    details = $" Details: {e.Message}";
                    return null;
                }
            }

            // Resolve the uri - without the anchor part.
            var schema = resolve(new Canonical(coreSchema, version, null));

            if (anchor is null)
                return schema is not null
                    ? new(schema, null, canonical)
                    : new(null, makeUnresolvableError($"Unable to resolve reference to profile '{canonical}'.{details}"), canonical);

            // If there is a subschema set, try to locate it.
            // Known weakness: subschema anchors win over profile-element ids. If an element id collides with a
            // subschema anchor, we return the subschema, which may still apply that element's own cardinality.
            if (schema?.FindFirstByAnchor(anchor) is { } subschema)
                return new(subschema, null, canonical);

            // Otherwise, the anchor may be the id of an element in the profile (profile-element extension), which the
            // resolver may build a schema for, even when the profile as a whole does not compile.
            var profileDetails = details;
            if (resolve(canonical) is { } elementSchema)
                return new(elementSchema, null, canonical);

            return schema is not null
                ? new(null, makeUnresolvableError($"Unable to locate anchor or element '{anchor}' within profile '{new Canonical(coreSchema, version, null)}'.{details}"), canonical)
                : new(null, makeUnresolvableError($"Unable to resolve reference to profile '{canonical}'.{profileDetails}"), canonical);
        }


        /// <summary>
        /// Validate and report on the consistency of supplied type information and profiles.
        /// </summary>
        /// <remarks>All parmaters are nullable to cater for both the static (compile time) and runtime use.</remarks>
        /// <param name="actualType">The actual type of the instance, as a full canonical.</param>
        /// <param name="declaredType">The declared type (from TypeRef.code) in the StructureDefinition, as a full canonical.</param>
        /// <param name="stated">A set of schema's to validate against, as for example declared by
        ///     TypeRef.target, Meta.profile or Extension.url</param>
        /// <param name="state">The validation state, used for the instance state (location) here.</param>
        /// <param name="location"></param>
        public static ResultReport ValidateConsistency(FhirSchema? actualType, Canonical? declaredType, FhirSchema[]? stated, ValidationState state, string location = "")
        {
            // If we have an instance type, it should be compatible with the declared type on the definition
            if (actualType is not null && declaredType is not null)
            {
                if (!isAssignable(actualType, declaredType))
                    return new IssueAssertion(Issue.CONTENT_ELEMENT_HAS_INCORRECT_TYPE,
                        $"The declared type of the element ({declaredType}) is incompatible with that of the instance ({actualType.Url})")
                        .asResult(location, state.Location.DefinitionPath);
            }

            static bool isAssignable(FhirSchema schema, Canonical @to) => schema.Url == to || schema.IsSupersetOf(to);

            var issues = new List<ResultReport>();

            // All stated profiles should be compatible with the actual and declared type for the element
            if (stated?.Any() == true)
            {
                foreach (var statedSchema in stated)
                {
                    if (declaredType is not null && !isAssignable(statedSchema, declaredType))
                        issues.Add(new IssueAssertion(Issue.CONTENT_ELEMENT_HAS_INCORRECT_TYPE,
                            $"The declared type of the instance ({declaredType}) is incompatible with that of the stated profile ({statedSchema.Url}), " +
                            $"an instance cannot be valid against both.").asResult(location, state.Location.DefinitionPath));

                    if (actualType is not null && !isAssignable(statedSchema, actualType.Url))
                        issues.Add(new IssueAssertion(Issue.CONTENT_ELEMENT_HAS_INCORRECT_TYPE,
                            $"The actual type of the instance ({actualType.Url}) is incompatible with that of the stated profile ({statedSchema.Url}), " +
                            $"an instance cannot be valid against both.").asResult(location, state.Location.DefinitionPath));
                }

            }

            return ResultReport.Combine(issues);
        }

        /// <summary>
        /// Calculate te minimal set of schema's that represent all constraints in the total set. 
        /// E.g. When both a more specialized schema and its base are in the total set, return just the more specialized schema.        
        /// </summary>
        /// <remarks>This function does not enforce consistency: if two profiles are not in each others lineage, they are both returned.</remarks>
        public static FhirSchema[] CalculateMinimalSet(IEnumerable<FhirSchema> schemas)
        {
            var minimal = new List<FhirSchema>(schemas);

            foreach (var schema in schemas)
            {
                // Remove redundant bases (which are subsets of more specialized profiles),
                // since the snapshots will contain their constraints anyway.
                minimal.RemoveAll(m => schema.IsSupersetOf(m.Url));
            }

            return minimal.ToArray();
        }
    }
}
#pragma warning restore CS0618 // Type or member is obsolete