using System.Collections.Generic;
using Hl7.Fhir.Model;
using Hl7.Fhir.Specification;

namespace Firely.Fhir.Validation.Compilation;

/// <summary>
/// Applies several correctors, in the order given, as if they were one.
/// </summary>
internal class CompositeCorrector(params Corrector[] correctors) : Corrector
{
    public override void CorrectDifferential(FhirRelease? fhirRelease, ICollection<ElementDefinition> elements, string url)
    {
        foreach (var corrector in correctors)
            corrector.CorrectDifferential(fhirRelease, elements, url);
    }

    public override void CorrectSnapshot(FhirRelease? fhirRelease, ICollection<ElementDefinition> elements)
    {
        foreach (var corrector in correctors)
            corrector.CorrectSnapshot(fhirRelease, elements);
    }
}
