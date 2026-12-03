import type { PlanManifestDto } from "@/hooks/useControlPlaneQueries";
import type { DriftFindingDto, HostDto, TenantSummaryDto } from "@/hooks/useControlPlaneQueries";
import { StatusBadge } from "@/components/StatusBadge";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";

type PlanStep = PlanManifestDto["steps"][number] & Record<string, unknown>;

export function renderStepSql(step: PlanStep): string {
  const type = String(step.type ?? "");
  const table = String(step.table ?? "<table_name>");
  switch (type) {
    case "AddColumn": {
      const col = String(step.column ?? "<column>");
      const sqlType = String(step.sqlType ?? "text");
      const nullable = step.nullable === false ? " NOT NULL" : "";
      const def = step.defaultExpression ? ` DEFAULT ${String(step.defaultExpression)}` : "";
      return `ALTER TABLE ${table} ADD COLUMN IF NOT EXISTS ${col} ${sqlType}${nullable}${def};`;
    }
    case "AddIndexConcurrently":
      return String(step.sql ?? `CREATE INDEX CONCURRENTLY IF NOT EXISTS ${String(step.indexName ?? "<index>")} ON ${table} (...);`);
    case "AddConstraintNotValid": {
      const name = String(step.constraintName ?? "<constraint>");
      const def = String(step.constraintDefinition ?? "<definition>");
      const notValid = step.notValid === false ? "" : " NOT VALID";
      return `ALTER TABLE ${table} ADD CONSTRAINT ${name} ${def}${notValid};`;
    }
    case "ValidateConstraint":
      return `ALTER TABLE ${table} VALIDATE CONSTRAINT ${String(step.constraintName ?? "<constraint>")};`;
    case "SetNotNull":
      return `ALTER TABLE ${table} ALTER COLUMN ${String(step.column ?? "<column>")} SET NOT NULL;`;
    case "Backfill":
      return String(step.sql ?? `-- Backfill ${table}`);
    case "DropColumn":
      return `ALTER TABLE ${table} DROP COLUMN IF EXISTS ${String(step.column ?? "<column>")};`;
    case "DropTable":
      return `DROP TABLE IF EXISTS ${table};`;
    case "RawSql":
      return String(step.sql ?? "-- Raw SQL");
    default:
      return JSON.stringify(step, null, 2);
  }
}

export function PlanStepsPreview({ manifest }: { manifest: PlanManifestDto }) {
  const steps = manifest?.steps ?? [];
  return (
    <div className="space-y-2.5">
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
        <span>
          Phase: <strong className="text-foreground">{manifest?.phase ?? "Unknown"}</strong> • Steps:{" "}
          <strong className="text-foreground">{steps.length}</strong>
        </span>
        <span>
          lock_timeout: <code className="font-mono">{manifest?.lockTimeoutMs ?? 2000}ms</code> • statement_timeout:{" "}
          <code className="font-mono">{manifest?.statementTimeoutMs ?? 30000}ms</code>
        </span>
      </div>

      <div className="max-h-56 space-y-2 overflow-y-auto pr-1">
        {steps.length === 0 ? (
          <p className="rounded-md border border-border bg-muted/20 p-3 text-center text-xs text-muted-foreground">
            No migration steps found in this plan manifest.
          </p>
        ) : (
          steps.map((rawStep, idx) => {
          const step = rawStep as PlanStep;
          const sql = renderStepSql(step);
          return (
            <div key={step.key} className="rounded-md border border-border bg-muted/30 p-2.5">
              <div className="mb-1.5 flex flex-wrap items-center justify-between gap-1.5 text-xs">
                <div className="flex items-center gap-2">
                  <span className="font-mono text-[11px] text-muted-foreground">#{idx + 1}</span>
                  <span className="font-medium text-foreground">{step.key}</span>
                  <span className="rounded bg-secondary px-1.5 py-0.5 font-mono text-[10px] text-secondary-foreground">
                    {String(step.type)}
                  </span>
                  {step.table && (
                    <span className="font-mono text-[11px] text-muted-foreground">
                      table: {String(step.table)}
                    </span>
                  )}
                </div>
                <div className="flex items-center gap-1.5 text-[10px]">
                  <span className="rounded border border-border px-1.5 py-0.5 text-muted-foreground">
                    {step.transactional ? "tx" : "non-tx"}
                  </span>
                  <span className="rounded border border-border px-1.5 py-0.5 text-muted-foreground">
                    {step.idempotent ? "idempotent" : "non-idempotent"}
                  </span>
                </div>
              </div>
              <pre className="overflow-x-auto whitespace-pre-wrap break-words rounded bg-background/80 p-2 font-mono text-[11px] leading-relaxed text-foreground">
                {sql}
              </pre>
            </div>
          );
        })
        )}
      </div>
    </div>
  );
}

export function FleetImpactDiff({
  planSequence,
  tenants,
  hosts,
  driftFindings,
}: {
  planSequence: number;
  tenants: TenantSummaryDto[];
  hosts: HostDto[];
  driftFindings: DriftFindingDto[];
}) {
  const pausedHosts = new Set(hosts.filter((h) => h.paused).map((h) => h.hostKey));
  const blockingDriftTenants = new Set(
    driftFindings
      .filter((d) => d.resolutionStatus === "Open" && d.severity === "Blocking")
      .map((d) => d.tenantId)
  );

  const rows = tenants.map((t) => {
    const currentSeq = t.lastAppliedSequence ?? null;
    const upToDate = currentSeq !== null && Number(currentSeq) >= Number(planSequence);
    const hostPaused = pausedHosts.has(t.hostKey);
    const hasDrift = blockingDriftTenants.has(t.tenantId);

    let outcome: "Migrate" | "UpToDate" | "Blocked" = "Migrate";
    let reason = `seq ${currentSeq ?? "none"} → ${planSequence}`;
    if (upToDate) {
      outcome = "UpToDate";
      reason = `Already at seq ${currentSeq}`;
    } else if (hasDrift) {
      outcome = "Blocked";
      reason = "Open blocking schema drift";
    } else if (hostPaused) {
      outcome = "Blocked";
      reason = `Host ${t.hostKey} paused`;
    }

    return { tenant: t, outcome, reason };
  });

  const migrateCount = rows.filter((r) => r.outcome === "Migrate").length;
  const upToDateCount = rows.filter((r) => r.outcome === "UpToDate").length;
  const blockedCount = rows.filter((r) => r.outcome === "Blocked").length;

  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
        <span className="font-medium text-foreground">Fleet Impact Diff ({tenants.length} tenants)</span>
        <div className="flex items-center gap-2 text-[11px]">
          <span className="text-emerald-600 dark:text-emerald-400">{migrateCount} to migrate</span>
          <span className="text-muted-foreground">• {upToDateCount} up-to-date</span>
          {blockedCount > 0 && (
            <span className="text-amber-600 dark:text-amber-400">• {blockedCount} blocked</span>
          )}
        </div>
      </div>

      <div className="max-h-40 min-w-0 overflow-auto rounded-md border border-border">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>Tenant</TableHead>
              <TableHead>Target</TableHead>
              <TableHead>Change</TableHead>
              <TableHead>Impact</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {rows.map(({ tenant, outcome, reason }) => (
              <TableRow key={tenant.tenantId}>
                <TableCell className="font-medium text-foreground">{tenant.slug}</TableCell>
                <TableCell className="font-mono text-[11px] text-muted-foreground">
                  {tenant.schemaName ?? tenant.isolationMode}
                </TableCell>
                <TableCell className="font-mono text-[11px] text-muted-foreground">{reason}</TableCell>
                <TableCell>
                  <StatusBadge
                    status={
                      outcome === "Migrate"
                        ? "Pending"
                        : outcome === "UpToDate"
                          ? "Succeeded"
                          : "BlockedByDrift"
                    }
                  />
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>
    </div>
  );
}
