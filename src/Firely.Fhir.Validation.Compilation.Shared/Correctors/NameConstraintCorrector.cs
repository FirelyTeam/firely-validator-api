#if R4_AND_LATER

using System.Collections.Generic;

namespace Firely.Fhir.Validation.Compilation;

/// <summary>
/// Corrects the "name" constraint (e.g. lib-0) of the canonical resources that do not need any other correction.
/// The resources that do (StructureDefinition, Questionnaire and OperationDefinition) have a corrector of their own.
/// </summary>
/// <remarks>
/// The published expressions use matches() without anchors, so they also accept names like '1abc' (see
/// <see cref="ConstraintsCorrector.RegisterNameConstraint"/>).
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
            ["PlanDefinition"]            = ("pdf-0", "cnl-0"),
            ["ResearchDefinition"]        = ("rsd-0", "rsd-0"),
            ["ResearchElementDefinition"] = ("red-0", "red-0"),
            ["RiskEvidenceSynthesis"]     = ("rvs-0", null),
            ["SearchParameter"]           = ("spd-0", "spd-0"),
            ["StructureMap"]              = ("smp-0", "smp-0"),
            ["TerminologyCapabilities"]   = ("tcp-0", "tcp-0"),
            ["TestScript"]                = ("tst-0", "tst-0"),
            ["ValueSet"]                  = ("vsd-0", "vsd-0"),
        };

    public NameConstraintCorrector(string resourceType) : base("http://hl7.org/fhir/StructureDefinition/" + resourceType)
    {
        var (r4Key, r4bKey) = NAME_CONSTRAINTS[resourceType];

        // In R4B the expression of ValueSet is published with a duplicated "name.exists() implies" prefix.
        RegisterNameConstraint(resourceType, r4Key, r4bKey, r4bDoubledExists: resourceType == "ValueSet");
    }
}

#endif
