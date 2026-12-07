# CLAUDE.md

## Assertion types (validators)

Repository standard: every `IAssertion` implementation lives in `src/Firely.Fhir.Validation` (usually `Impl/`), never in the compilation projects (`Firely.Fhir.Validation.Compilation*`), and is public, like its siblings. Do not make one `internal` to avoid a public API change.

A new assertion type needs:

- `[DataContract]` on the class and `[DataMember]` on each serialized property, so compiled schemas can be serialized with MessagePack. Each property needs a private setter or a constructor parameter of the same name. `MessagePackContractTests` checks this.
- `[EditorBrowsable(EditorBrowsableState.Never)]` and the `Experimental`/`Obsolete` pair, as on `CardinalityValidator`.
- XML docs on its public members, and its entries in `src/Firely.Fhir.Validation/PublicAPI.Unshipped.txt`.

`CompilationDefinesNoAssertionTypes` in the compilation tests fails when an assertion type ends up in a compilation project.
