#if R4_AND_LATER

using Hl7.Fhir.Specification;
using System.Collections.Generic;

namespace Firely.Fhir.Validation.Compilation;

/// <summary>
/// Corrects the "name" constraint (e.g. lib-0) of the canonical resources in R4 and R4B.
/// </summary>
/// <remarks>
/// The published expressions use matches() without anchors, and FHIRPath matches() is a partial match, so they also
/// accept names like '1abc'. The correction anchors the pattern.
/// The CorrectorFactory runs this corrector next to the other corrector of the resource type, if any.
/// So a resource type that needs another correction as well does not have to be treated differently.
/// </remarks>
internal class NameConstraintCorrector : ConstraintsCorrector
{
    /// <summary>
    /// The resource types and the key of their "name" constraint in R4 and R4B. A key is null if the
    /// resource, or the constraint, does not exist in that release.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, (string? R4Key, string? R4BKey)> NAME_CONSTRAINTS =
        new Dictionary<string, (string? R4Key, string? R4BKey)>
        {
            ["ActivityDefinition"]        = ("adf-0", "cnl-0"),
            ["CapabilityStatement"]       = ("cpb-0", "cpb-0"),
            ["ChargeItemDefinition"]      = ("cid-0", "cid-0"),
            ["Citation"]                  = (null, "cnl-0"),
            ["CodeSystem"]                = ("csd-0", "csd-0"),
            ["CompartmentDefinition"]     = ("cpd-0", "cpd-0"),
            ["ConceptMap"]                = ("cmd-0", "cmd-0"),
            ["EffectEvidenceSynthesis"]   = ("ees-0", null),
            ["EventDefinition"]           = ("evd-0", "evd-0"),
            ["Evidence"]                  = ("evi-0", "cnl-0"),
            ["EvidenceReport"]            = (null, "cnl-0"),
            ["EvidenceVariable"]          = ("evv-0", "cnl-0"),
            ["ExampleScenario"]           = ("esc-0", "esc-0"),
            ["GraphDefinition"]           = ("gdf-0", "gdf-0"),
            ["ImplementationGuide"]       = ("ig-0", "ig-0"),
            ["Library"]                   = ("lib-0", "cnl-0"),
            ["Measure"]                   = ("mea-0", "cnl-0"),
            ["MessageDefinition"]         = ("msd-0", "msd-0"),
            ["NamingSystem"]              = ("nsd-0", "nsd-0"),
            ["OperationDefinition"]       = ("opd-0", "opd-0"),
            ["PlanDefinition"]            = ("pdf-0", "cnl-0"),
            ["Questionnaire"]             = ("que-0", "que-0"),
            ["ResearchDefinition"]        = ("rsd-0", "rsd-0"),
            ["ResearchElementDefinition"] = ("red-0", "red-0"),
            ["RiskEvidenceSynthesis"]     = ("rvs-0", null),
            ["SearchParameter"]           = ("spd-0", "spd-0"),
            ["StructureDefinition"]       = ("sdf-0", "sdf-0"),
            ["StructureMap"]              = ("smp-0", "smp-0"),
            ["TerminologyCapabilities"]   = ("tcp-0", "tcp-0"),
            ["TestScript"]                = ("tst-0", "tst-0"),
            ["ValueSet"]                  = ("vsd-0", "vsd-0"),
        };

    private const string UNANCHORED_REGEX = "name.matches('[A-Z]([A-Za-z0-9_]){0,254}')";
    private const string ANCHORED_REGEX = "name.exists() implies name.matches('^[A-Z]([A-Za-z0-9_]){0,254}$')";

    public NameConstraintCorrector(string resourceType) : base("http://hl7.org/fhir/StructureDefinition/" + resourceType)
    {
        var (r4Key, r4bKey) = NAME_CONSTRAINTS[resourceType];

        if (r4Key is not null)
            RegisterInvalidConstraint(resourceType, r4Key, UNANCHORED_REGEX, ANCHORED_REGEX, FhirRelease.R4);

        if (r4bKey is not null)
        {
            // In R4B the expression of ValueSet is published with a duplicated "name.exists() implies" prefix.
            var r4bExpression = "name.exists() implies " + UNANCHORED_REGEX;
            if (resourceType == "ValueSet")
                r4bExpression = "name.exists() implies " + r4bExpression;

            RegisterInvalidConstraint(resourceType, r4bKey, r4bExpression, ANCHORED_REGEX, FhirRelease.R4B);
        }
    }
}

#endif
