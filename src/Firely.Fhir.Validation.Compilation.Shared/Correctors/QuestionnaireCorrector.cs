#if R4_AND_LATER

using Hl7.Fhir.Specification;

namespace Firely.Fhir.Validation.Compilation;

internal class QuestionnaireCorrector : ConstraintsCorrector
{
    public QuestionnaireCorrector() : base("http://hl7.org/fhir/StructureDefinition/Questionnaire")
    {
        RegisterNameConstraint("Questionnaire", "que-0", "que-0");

        // correct datatype in expression:
        RegisterInvalidConstraint("Questionnaire.item.enableWhen",
                                  "que-7",
                                  "operator = 'exists' implies (answer is Boolean)",
                                  "operator = 'exists' implies (answer is boolean)",
                                  FhirRelease.R4);
    }
}

#endif