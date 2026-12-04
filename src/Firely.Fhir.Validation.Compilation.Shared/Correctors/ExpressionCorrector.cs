#if R4_AND_LATER

using Hl7.Fhir.Specification;

namespace Firely.Fhir.Validation.Compilation;

internal class ExpressionCorrector : ConstraintsCorrector
{
    public ExpressionCorrector() : base("http://hl7.org/fhir/StructureDefinition/Expression")
    {
        // matches() succeeds on a partial match, so without ^ and $ an invalid name like '1bad' is accepted through
        // its substring 'bad'. The escape \_ is replaced by _, because .NET regular expressions reject \_
        // ("Unrecognized escape sequence") in SDK versions that pass the pattern to .NET unchanged.
        RegisterInvalidConstraint("Expression",
                                  "exp-2",
                                  @"name.hasValue() implies name.matches('[A-Za-z][A-Za-z0-9\\_]{0,63}')",
                                  @"name.hasValue() implies name.matches('^[A-Za-z][A-Za-z0-9_]{0,63}$')",
                                  FhirRelease.R5);
    }
}

#endif
