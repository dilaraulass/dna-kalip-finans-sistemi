# Contract milestone backfill

Resynchronizes explicitly selected multi-mold TMP supplier contracts after the
per-mold split rule changes. The default mode writes inside a serializable
transaction, verifies the result, and rolls back. `--apply` commits only after
all validations pass.

The connection string is read only from
`ConnectionStrings__DefaultConnection`. The tool refuses databases other than
`DnaKalipDb` and never discovers target contracts automatically.

```powershell
dotnet run --project backend-dna/tools/ContractMilestoneBackfill -- `
  --contracts=DNA-26-TMP-001,DNA-26-TMP-004,DNA-26-TMP-035,DNA-26-TMP-037

dotnet run --project backend-dna/tools/ContractMilestoneBackfill -- `
  --contracts=DNA-26-TMP-001,DNA-26-TMP-004,DNA-26-TMP-035,DNA-26-TMP-037 `
  --apply
```
