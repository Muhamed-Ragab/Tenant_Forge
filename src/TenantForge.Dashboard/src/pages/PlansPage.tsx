import { useState } from "react";
import { CheckCircle2, Eye, FileCheck2, Plus } from "lucide-react";
import { useActorContext } from "@/hooks/useActorContext";
import {
  useApprovePlan,
  useLintPlan,
  usePlanDetail,
  usePlans,
  usePublishPlan,
  type PlanLintResponse,
  type PlanManifestDto,
} from "@/hooks/useControlPlaneQueries";
import { PlanStepsPreview } from "@/components/PlanSqlPreview";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { StatusBadge } from "@/components/StatusBadge";

const VALID_PHASES = new Set(["Expand", "Backfill", "Contract"]);
const VALID_STEP_TYPES = new Set([
  "AddColumn",
  "AddIndexConcurrently",
  "AddConstraintNotValid",
  "ValidateConstraint",
  "SetNotNull",
  "Backfill",
  "DropColumn",
  "DropTable",
  "RawSql",
]);

const SAMPLE_MANIFEST = JSON.stringify(
  {
    phase: "Expand",
    requiresSequence: null,
    steps: [
      {
        type: "AddColumn",
        key: "add_audit_col",
        table: "orders",
        column: "correlation_id",
        sqlType: "text",
        nullable: true,
        transactional: true,
        idempotent: true,
      },
    ],
  },
  null,
  2
);

export function PlansPage() {
  const { data: plans = [], isLoading } = usePlans();
  const lintPlan = useLintPlan();
  const publishPlan = usePublishPlan();
  const { identity } = useActorContext();
  const approvePlan = useApprovePlan();

  const [dialogOpen, setDialogOpen] = useState(false);
  const [inspectPlanId, setInspectPlanId] = useState<string | null>(null);
  const { data: inspectedPlan, isLoading: inspectLoading } = usePlanDetail(
    inspectPlanId ?? undefined
  );
  const [version, setVersion] = useState("2026.12.02.1");
  const [sequence, setSequence] = useState(1);
  const [requiresApproval, setRequiresApproval] = useState(false);
  const [manifestJson, setManifestJson] = useState(SAMPLE_MANIFEST);
  const [parseError, setParseError] = useState<string | null>(null);
  const [lintResult, setLintResult] = useState<PlanLintResponse | null>(null);

  const parseManifest = (): PlanManifestDto | null => {
    try {
      const parsed = JSON.parse(manifestJson) as Record<string, unknown>;
      if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) {
        setParseError("Manifest must be a JSON object.");
        return null;
      }
      if (!version.trim()) {
        setParseError("Version input requires a non-empty string.");
        return null;
      }
      parsed.version = version.trim();
      if (!Number.isInteger(sequence) || sequence < 1) {
        setParseError("Sequence input must be a positive integer.");
        return null;
      }
      parsed.sequence = sequence;

      if (parsed.requiresSequence !== undefined && parsed.requiresSequence !== null) {
        const rawReqSeq =
          typeof parsed.requiresSequence === "string" && parsed.requiresSequence.trim() !== ""
            ? Number(parsed.requiresSequence.trim())
            : parsed.requiresSequence;
        if (
          typeof rawReqSeq !== "number" ||
          !Number.isInteger(rawReqSeq) ||
          rawReqSeq < 1
        ) {
          setParseError("Manifest 'requiresSequence' must be null or a positive integer.");
          return null;
        }
        parsed.requiresSequence = rawReqSeq;
      }
      if (typeof parsed.phase !== "string" || !VALID_PHASES.has(parsed.phase)) {
        setParseError("Manifest 'phase' must be one of: Expand, Backfill, Contract.");
        return null;
      }
      if (!Array.isArray(parsed.steps) || parsed.steps.length === 0) {
        setParseError("Manifest 'steps' must be a non-empty array.");
        return null;
      }
      for (let i = 0; i < parsed.steps.length; i++) {
        const step = parsed.steps[i] as Record<string, unknown> | null;
        if (!step || typeof step !== "object" || Array.isArray(step)) {
          setParseError(`Step ${i + 1} must be a JSON object.`);
          return null;
        }
        if (typeof step.type !== "string" || !VALID_STEP_TYPES.has(step.type)) {
          setParseError(
            `Step ${i + 1} requires a valid 'type' (${Array.from(VALID_STEP_TYPES).join(", ")}).`
          );
          return null;
        }
        if (typeof step.key !== "string" || !step.key.trim()) {
          setParseError(`Step ${i + 1} requires a non-empty string 'key'.`);
          return null;
        }
        for (const boolField of ["transactional", "idempotent", "nullable", "acknowledged"] as const) {
          if (step[boolField] !== undefined && typeof step[boolField] !== "boolean") {
            setParseError(`Step ${i + 1} field '${boolField}' must be a boolean (true/false).`);
            return null;
          }
        }
      }
      setParseError(null);
      return parsed as unknown as PlanManifestDto;
    } catch (err) {
      setParseError(err instanceof Error ? err.message : "Invalid JSON");
      return null;
    }
  };

  const handleLint = async () => {
    const manifest = parseManifest();
    if (!manifest) return;
    const res = await lintPlan.mutateAsync(manifest);
    setLintResult(res);
  };

  const handlePublish = async () => {
    const manifest = parseManifest();
    if (!manifest) return;
    await publishPlan.mutateAsync({
      version,
      sequence,
      manifest,
      requiresApproval,
    });
    setDialogOpen(false);
    setLintResult(null);
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <h1 className="text-xl font-bold tracking-tight text-foreground">
            Migration Plans & Linter
          </h1>
          <p className="text-xs text-muted-foreground">
            Immutable canonical-checksummed plans with lock-risk linting and four-eyes approvals.
          </p>
        </div>

        <Button
          onClick={() => {
            const nextSeq =
              plans.length > 0 ? Math.max(...plans.map((p) => p.sequence)) + 1 : 1;
            setSequence(nextSeq);
            setLintResult(null);
            setParseError(null);
            setDialogOpen(true);
          }}
        >
          <Plus className="h-4 w-4" aria-hidden="true" />
          Lint & Publish Plan
        </Button>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Published Plans</CardTitle>
          <CardDescription>
            Plans are immutable once published and re-verified by checksum at worker claim time.
          </CardDescription>
        </CardHeader>
        <CardContent>
          {isLoading ? (
            <p className="py-8 text-center text-xs text-muted-foreground">Loading plans...</p>
          ) : plans.length === 0 ? (
            <p className="py-8 text-center text-xs text-muted-foreground">No plans published yet.</p>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Version</TableHead>
                  <TableHead>Seq</TableHead>
                  <TableHead>Phase</TableHead>
                  <TableHead>Lock Risk</TableHead>
                  <TableHead>Approval</TableHead>
                  <TableHead>Checksum</TableHead>
                  <TableHead>Published By</TableHead>
                  <TableHead className="text-right">Action</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {plans.map((p) => (
                  <TableRow key={p.planId}>
                    <TableCell className="font-semibold">{p.version}</TableCell>
                    <TableCell className="font-mono">{p.sequence}</TableCell>
                    <TableCell>
                      <Badge variant="secondary">{p.phase}</Badge>
                    </TableCell>
                    <TableCell>
                      <StatusBadge status={p.estimatedLockRisk} />
                    </TableCell>
                    <TableCell>
                      {p.isApproved ? (
                        <StatusBadge status="Active" />
                      ) : p.requiresApproval ? (
                        <StatusBadge status="Medium" />
                      ) : (
                        <Badge variant="outline">Not Required</Badge>
                      )}
                    </TableCell>
                    <TableCell className="font-mono text-[11px] text-muted-foreground">
                      {p.checksum.slice(0, 12)}…
                    </TableCell>
                    <TableCell>{p.publishedBy}</TableCell>
                    <TableCell className="text-right">
                      <div className="inline-flex items-center justify-end gap-2">
                        <Button
                          size="sm"
                          variant="ghost"
                          onClick={() => setInspectPlanId(p.planId)}
                        >
                          <Eye className="h-3.5 w-3.5" aria-hidden="true" />
                          Inspect
                        </Button>
                        {!p.isApproved && (
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={approvePlan.isPending || p.publishedBy === identity.actorId}
                            title={
                              p.publishedBy === identity.actorId
                                ? "Four-eyes separation of duties: publisher cannot approve their own plan."
                                : undefined
                            }
                            onClick={() => approvePlan.mutate({ planId: p.planId })}
                          >
                            <CheckCircle2 className="h-3.5 w-3.5" aria-hidden="true" />
                            Approve
                          </Button>
                        )}
                      </div>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>

      <Dialog open={dialogOpen} onOpenChange={setDialogOpen}>
        <DialogContent className="max-w-2xl">
          <DialogHeader>
            <DialogTitle>Lint & Publish Migration Plan</DialogTitle>
            <DialogDescription>
              Run the PostgreSQL lock-safety linter before publishing an immutable plan.
            </DialogDescription>
          </DialogHeader>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div className="space-y-1">
              <label htmlFor="plan-version" className="block text-xs font-medium">
                Version
              </label>
              <Input
                id="plan-version"
                value={version}
                onChange={(e) => setVersion(e.target.value)}
              />
            </div>
            <div className="space-y-1">
              <label htmlFor="plan-seq" className="block text-xs font-medium">
                Sequence
              </label>
              <Input
                id="plan-seq"
                type="number"
                min={1}
                value={sequence}
                onChange={(e) => setSequence(Number(e.target.value) || 1)}
              />
            </div>
          </div>

          <label className="flex cursor-pointer items-center gap-2 text-xs text-foreground">
            <Checkbox
              checked={requiresApproval}
              onCheckedChange={(checked) => setRequiresApproval(checked === true)}
            />
            Require four-eyes approval before rollout
          </label>

          <div className="space-y-1">
            <div className="flex items-center justify-between">
              <label htmlFor="plan-manifest" className="block text-xs font-medium">
                Plan Manifest JSON
              </label>
              <button
                type="button"
                className="text-xs text-muted-foreground underline hover:text-foreground"
                onClick={() => {
                  setManifestJson(SAMPLE_MANIFEST);
                  setParseError(null);
                  setLintResult(null);
                }}
              >
                Reset sample
              </button>
            </div>
            <Textarea
              id="plan-manifest"
              className="font-mono text-xs"
              rows={10}
              value={manifestJson}
              onChange={(e) => {
                setManifestJson(e.target.value);
                setParseError(null);
                setLintResult(null);
              }}
            />
            {parseError && <p className="text-xs text-destructive">{parseError}</p>}
          </div>

          {lintResult && (
            <div className="rounded-md border border-border bg-muted/40 p-3 text-xs">
              <div className="flex items-center justify-between font-semibold">
                <span>Lint Result: {lintResult.passed ? "PASSED" : "FAILED"}</span>
                <StatusBadge status={String(lintResult.estimatedLockRisk)} />
              </div>
              <div className="mt-1 font-mono text-[11px] text-muted-foreground">
                Checksum: {lintResult.canonicalChecksum}
              </div>
              {lintResult.findings.length > 0 && (
                <ul className="mt-2 space-y-1">
                  {lintResult.findings.map((f, idx) => (
                    <li key={idx} className="text-foreground">
                      <span className="font-mono font-semibold">[{f.ruleId}]</span> {f.message}
                    </li>
                  ))}
                </ul>
              )}
            </div>
          )}

          <DialogFooter>
            <Button variant="outline" disabled={lintPlan.isPending} onClick={() => void handleLint()}>
              <FileCheck2 className="h-4 w-4" aria-hidden="true" />
              {lintPlan.isPending ? "Linting..." : "Run Linter"}
            </Button>
            <Button disabled={publishPlan.isPending} onClick={() => void handlePublish()}>
              {publishPlan.isPending ? "Publishing..." : "Publish Plan"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={inspectPlanId !== null} onOpenChange={(o) => !o && setInspectPlanId(null)}>
        <DialogContent className="max-h-[90vh] max-w-2xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {inspectedPlan ? `Plan v${inspectedPlan.version} (seq ${inspectedPlan.sequence})` : "Plan Details"}
            </DialogTitle>
            <DialogDescription>
              Immutable canonical manifest, SQL step preview, and lint verification.
            </DialogDescription>
          </DialogHeader>
          {inspectLoading ? (
            <p className="py-6 text-center text-xs text-muted-foreground">Loading plan manifest...</p>
          ) : inspectedPlan ? (
            <div className="space-y-4">
              <div className="rounded-md border border-border bg-muted/30 p-2.5 text-xs">
                <div className="text-muted-foreground">Canonical SHA-256 Checksum</div>
                <div className="mt-0.5 break-all font-mono text-[11px] text-foreground">
                  {inspectedPlan.checksum}
                </div>
              </div>
              <PlanStepsPreview manifest={inspectedPlan.manifest} />
            </div>
          ) : null}
          <DialogFooter>
            <Button variant="outline" onClick={() => setInspectPlanId(null)}>
              Close
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
