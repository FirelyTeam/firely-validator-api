/*
 * Copyright (c) 2026, Firely (info@fire.ly) and contributors
 * See the file CONTRIBUTORS for details.
 *
 * This file is licensed under the BSD 3-Clause license
 * available at https://github.com/FirelyTeam/firely-validator-api/blob/main/LICENSE
 */
using Hl7.Fhir.Model;
using Hl7.Fhir.Specification.Navigation;
using System.Collections.Generic;
using System.Linq;

#pragma warning disable CS0618 // Type or member is obsolete
namespace Firely.Fhir.Validation.Compilation
{
    /// <summary>
    /// The schema builder for the <see cref="MustHaveValueValidator"/>, from <c>ElementDefinition.mustHaveValue</c>
    /// and <c>ElementDefinition.valueAlternatives</c>.
    /// </summary>
    /// <remarks>Both are elements of ElementDefinition from R5 on. Earlier versions carry them as the
    /// cross-version extensions from the <c>hl7.fhir.uv.xver-r5.*</c> packages, which are read in every version.</remarks>
    internal class MustHaveValueBuilder : ISchemaBuilder
    {
        internal const string MUST_HAVE_VALUE_EXTENSION = "http://hl7.org/fhir/5.0/StructureDefinition/extension-ElementDefinition.mustHaveValue";
        internal const string VALUE_ALTERNATIVES_EXTENSION = "http://hl7.org/fhir/5.0/StructureDefinition/extension-ElementDefinition.valueAlternatives";

        /// <inheritdoc/>
        public IEnumerable<IAssertion> Build(ElementDefinitionNavigator nav, ElementConversionMode? conversionMode = ElementConversionMode.Full)
        {
            // Like the other constraints on the element itself, this is not part of an element referring to a backbone type (see eld-5).
            if (conversionMode == ElementConversionMode.ContentReference) yield break;

            var def = nav.Current;

            // eld-28 forbids valueAlternatives when mustHaveValue is true. Should a profile have both anyway,
            // the stricter mustHaveValue wins.
            if (mustHaveValue(def))
            {
                yield return new MustHaveValueValidator(mustHaveValue: true);
                yield break;
            }

            var alternatives = valueAlternatives(def);
            if (alternatives.Count > 0)
                yield return new MustHaveValueValidator(mustHaveValue: false, alternatives);
        }

        private static bool mustHaveValue(ElementDefinition def)
        {
#if !STU3
            if (def.MustHaveValue == true) return true;
#endif
            return def.GetExtension(MUST_HAVE_VALUE_EXTENSION)?.Value is FhirBoolean { Value: true };
        }

        private static List<string> valueAlternatives(ElementDefinition def)
        {
            // The extension's value is a canonical from R4 on, and a uri in STU3.
            var fromExtensions = def.Extension
                .Where(e => e.Url == VALUE_ALTERNATIVES_EXTENSION)
                .Select(e => e.Value switch
                {
#if !STU3
                    Hl7.Fhir.Model.Canonical canonical => canonical.Value,
#endif
                    FhirUri uri => uri.Value,
                    _ => null
                });
#if !STU3
            var fromElement = def.ValueAlternatives ?? [];
#else
            var fromElement = Enumerable.Empty<string>();
#endif
            // MustHaveValueValidator drops blanks, versions and duplicates.
            return fromElement.Concat(fromExtensions)
                .Where(url => !string.IsNullOrWhiteSpace(url))
                .Select(url => url!)
                .ToList();
        }
    }
}
#pragma warning restore CS0618 // Type or member is obsolete
