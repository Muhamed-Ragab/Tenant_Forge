import { useState } from "react";
import { Link, useParams } from "@tanstack/react-router";
import { ArrowLeft, CheckCircle2, Pause, Play, Radio, RotateCcw, ShieldOff, XOctagon } from "lucide-react";
import { Bar, BarChart, CartesianGrid, XAxis, YAxis } from "recharts";
import {
  useRun,
  useRunAction,
  useRunTargets,
  useTargetAction,
} from "@/hooks/useControlPlaneQueries";
import { useRunStream } from "@/hooks/useRunStream";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Input } from "@/components/ui/input";
import { ChartContainer, ChartTooltip, type ChartConfig } from "@/components/ui/chart";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { StatusBadge } from "@/components/StatusBadge";
import { ConfirmReasonDialog } from "@/components/ConfirmReasonDialog";

const outcomeChartConfig: ChartConfig = {
  count: { label: "Targets", color: "#2563EB" },
};

export function RunDetailPage() {
  const { runId } = useParams({ from: "/runs/$runId" });
  const { data: runData, isLoading } = useRun(runId);
  const { data: targets = [] } = useRunTargets(runId);
  const runAction = useRunAction(runId);
  const targetAction = useTargetAction(runId);

  const run = runData?.run;
  const isTerminal =
    run?.status === "Completed" ||
    run?.status === "CompletedWithExceptions" ||
    run?.status === "Aborted";

  const { connected, streamError } = useRunStream(runId, Boolean(run && !isTerminal));

  const [search, setSearch] = useState("");
  const [confirmOp, setConfirmOp] = useState<{
    kind: "run" | "target";
    action: "pause" | "abort" | "accept-exceptions" | "quarantine";
    targetId?: string;
    title: string;
    description: string;
    variant: "default" | "destructive" | "accent";
  } | null>(null);

  if (isLoading || !run) {
    return (
      <div className="py-12 text-center text-xs text-muted-foreground">
        {isLoading ? "Loading run details..." : "Migration run not found."}
      </div>
    );
  }

  const totalTargets = Number(run.totalTargets);
  const succeededTargets = Number(run.succeededTargets);
  const failedTargets = Number(run.failedTargets);
  const blockedByDriftTargets = Number(run.blockedByDriftTargets);
  const quarantinedTargets = Number(run.quarantinedTargets);
  const rowVersion = Number(run.rowVersion);

  const pendingCount = Math.max(
    0,
    totalTargets -
      succeededTargets -
      failedTargets -
      blockedByDriftTargets -
      quarantinedTargets
  );

  const chartData = [
    { state: "Succeeded", count: succeededTargets },
    { state: "Pending/Active", count: pendingCount },
    { state: "Failed", count: failedTargets },
    { state: "Drift", count: blockedByDriftTargets },
    { state: "Quarantined", count: quarantinedTargets },
  ];

  const filteredTargets = targets.filter(
    (t) =>
      t.tenantSlug.toLowerCase().includes(search.toLowerCase()) ||
      t.hostKey.toLowerCase().includes(search.toLowerCase()) ||
      t.status.toLowerCase().includes(search.toLowerCase())
  );

  return (
    <div className="space-y-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div className="space-y-1">
          <Link
            to="/runs"
            className="inline-flex items-center gap-1 text-xs font-medium text-primary hover:underline"
          >
            <ArrowLeft className="h-3.5 w-3.5" aria-hidden="true" />
            Back to Runs
          </Link>
          <div className="flex flex-wrap items-center gap-2.5">
            <h1 className="font-mono text-lg font-bold text-foreground">Run {run.runId}</h1>
            <StatusBadge status={run.status} />
            <Badge
              variant="outline"
              className={
                connected
                  ? "border-emerald-200 bg-emerald-50 text-emerald-800 dark:border-emerald-800/60 dark:bg-emerald-950/60 dark:text-emerald-300"
                  : undefined
              }
            >
              <Radio className="h-3 w-3" aria-hidden="true" />
              {connected ? "SSE Live" : isTerminal ? "Terminal" : "Polling"}
            </Badge>
          </div>
          {streamError && <p className="text-[11px] text-muted-foreground">{streamError}</p>}
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {run.status === "CanaryWaitingApproval" && (
            <Button
              size="sm"
              disabled={runAction.isPending}
              onClick={() =>
                void runAction.mutateAsync({
                  action: "canary-approve",
                  rowVersion,
                })
              }
            >
              <CheckCircle2 className="h-3.5 w-3.5" aria-hidden="true" />
              Approve Canary
            </Button>
          )}

          {(run.status === "PausedByOperator" || run.status === "PausedByBreaker") && (
            <Button
              size="sm"
              disabled={runAction.isPending}
              onClick={() =>
                void runAction.mutateAsync({ action: "resume", rowVersion })
              }
            >
              <Play className="h-3.5 w-3.5" aria-hidden="true" />
              Resume
            </Button>
          )}

          {!isTerminal &&
            run.status !== "PausedByOperator" &&
            run.status !== "PausedByBreaker" && (
              <Button
                size="sm"
                variant="outline"
                onClick={() =>
                  setConfirmOp({
                    kind: "run",
                    action: "pause",
                    title: "Pause Migration Run",
                    description:
                      "Workers will stop claiming new targets for this run. In-flight targets finish safely.",
                    variant: "accent",
                  })
                }
              >
                <Pause className="h-3.5 w-3.5" aria-hidden="true" />
                Pause
              </Button>
            )}

          {!isTerminal && (
            <Button
              size="sm"
              variant="destructive"
              onClick={() =>
                setConfirmOp({
                  kind: "run",
                  action: "abort",
                  title: "Abort Migration Run",
                  description:
                    "Permanently aborts this rollout. Recovery is forward-only via a compensating plan.",
                  variant: "destructive",
                })
              }
            >
              <XOctagon className="h-3.5 w-3.5" aria-hidden="true" />
              Abort Run
            </Button>
          )}

          {!isTerminal && (failedTargets > 0 || quarantinedTargets > 0) && (
            <Button
              size="sm"
              variant="secondary"
              onClick={() =>
                setConfirmOp({
                  kind: "run",
                  action: "accept-exceptions",
                  title: "Accept Exceptions & Complete",
                  description:
                    "Marks the run as CompletedWithExceptions while leaving failed/quarantined tenants recorded.",
                  variant: "default",
                })
              }
            >
              Accept Exceptions
            </Button>
          )}
        </div>
      </div>

      {/* Outcome Chart + Metadata */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-3">
        <Card className="lg:col-span-2">
          <CardHeader>
            <CardTitle>Target Outcome Breakdown</CardTitle>
            <CardDescription>
              ETag RowVersion: <span className="font-mono">{run.rowVersion}</span> · Max
              Parallelism: {run.maxParallelism}
            </CardDescription>
          </CardHeader>
          <CardContent>
            <ChartContainer config={outcomeChartConfig} className="h-44">
              <BarChart data={chartData}>
                <CartesianGrid strokeDasharray="3 3" stroke="var(--tf-border)" />
                <XAxis dataKey="state" tick={{ fill: "var(--tf-muted-foreground)", fontSize: 11 }} />
                <YAxis allowDecimals={false} tick={{ fill: "var(--tf-muted-foreground)", fontSize: 11 }} />
                <ChartTooltip />
                <Bar dataKey="count" name="Targets" fill="var(--tf-primary)" radius={[4, 4, 0, 0]} />
              </BarChart>
            </ChartContainer>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Run Telemetry</CardTitle>
            <CardDescription>Control-plane timestamps & pause state.</CardDescription>
          </CardHeader>
          <CardContent className="space-y-2 text-xs">
            <div className="flex justify-between">
              <span className="text-muted-foreground">Plan ID</span>
              <span className="font-mono">{run.planId.slice(0, 8)}</span>
            </div>
            <div className="flex justify-between">
              <span className="text-muted-foreground">Created</span>
              <span>{new Date(run.createdAt).toLocaleString()}</span>
            </div>
            <div className="flex justify-between">
              <span className="text-muted-foreground">Started</span>
              <span>{run.startedAt ? new Date(run.startedAt).toLocaleString() : "—"}</span>
            </div>
            <div className="flex justify-between">
              <span className="text-muted-foreground">Completed</span>
              <span>{run.completedAt ? new Date(run.completedAt).toLocaleString() : "—"}</span>
            </div>
            {run.pauseReason && (
              <div className="mt-2 rounded-md border border-amber-200 bg-amber-50 p-2 text-amber-900 dark:border-amber-800/60 dark:bg-amber-950/50 dark:text-amber-200">
                <span className="font-semibold">Pause reason:</span> {run.pauseReason}
              </div>
            )}
          </CardContent>
        </Card>
      </div>

      {/* Targets Table */}
      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <CardTitle>Tenant Targets ({targets.length})</CardTitle>
            <CardDescription>
              Per-tenant lease fencing (`lease_epoch`), SQLSTATE, and sanitized diagnostics.
            </CardDescription>
          </div>
          <Input
            placeholder="Filter by tenant, host, or status..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            className="h-8 w-full sm:w-64"
          />
        </CardHeader>
        <CardContent>
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Tenant</TableHead>
                <TableHead>Host</TableHead>
                <TableHead>Ring / Batch</TableHead>
                <TableHead>Status</TableHead>
                <TableHead>Attempts</TableHead>
                <TableHead>Lease (Epoch)</TableHead>
                <TableHead>Sanitized Error / SQLSTATE</TableHead>
                <TableHead className="text-right">Actions</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {filteredTargets.map((t) => (
                <TableRow key={t.targetId}>
                  <TableCell className="font-medium">{t.tenantSlug}</TableCell>
                  <TableCell className="font-mono text-muted-foreground">{t.hostKey}</TableCell>
                  <TableCell>
                    R{t.ring} · B{t.batchNumber}
                  </TableCell>
                  <TableCell>
                    <StatusBadge status={t.status} />
                  </TableCell>
                  <TableCell>{t.attemptCount}</TableCell>
                  <TableCell className="font-mono text-[11px]">
                    {t.leaseOwner ? `${t.leaseOwner} (#${t.leaseEpoch})` : `— (#${t.leaseEpoch})`}
                  </TableCell>
                  <TableCell className="max-w-xs truncate text-muted-foreground">
                    {t.lastSqlState && (
                      <span className="mr-1.5 font-mono text-red-700 dark:text-red-400">
                        [{t.lastSqlState}]
                      </span>
                    )}
                    {t.sanitizedErrorMessage ?? "—"}
                  </TableCell>
                  <TableCell className="text-right">
                    <div className="inline-flex gap-1.5">
                      {(t.status === "Failed" || t.status === "Quarantined") && (
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={targetAction.isPending}
                          onClick={() =>
                            void targetAction.mutateAsync({
                              targetId: t.targetId,
                              action: "retry",
                            })
                          }
                        >
                          <RotateCcw className="h-3 w-3" aria-hidden="true" />
                          Retry
                        </Button>
                      )}
                      {t.status !== "Succeeded" && t.status !== "Quarantined" && (
                        <Button
                          size="sm"
                          variant="ghost"
                          onClick={() =>
                            setConfirmOp({
                              kind: "target",
                              action: "quarantine",
                              targetId: t.targetId,
                              title: `Quarantine ${t.tenantSlug}`,
                              description:
                                "Removes this tenant target from automatic retries until manually retried.",
                              variant: "accent",
                            })
                          }
                        >
                          <ShieldOff className="h-3 w-3" aria-hidden="true" />
                          Quarantine
                        </Button>
                      )}
                    </div>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </CardContent>
      </Card>

      <ConfirmReasonDialog
        open={Boolean(confirmOp)}
        onOpenChange={(open) => !open && setConfirmOp(null)}
        title={confirmOp?.title ?? ""}
        description={confirmOp?.description ?? ""}
        confirmLabel="Confirm"
        variant={confirmOp?.variant ?? "destructive"}
        isSubmitting={runAction.isPending || targetAction.isPending}
        onConfirm={async (reason) => {
          if (!confirmOp) return;
          if (confirmOp.kind === "run" && confirmOp.action !== "quarantine") {
            await runAction.mutateAsync({
              action: confirmOp.action,
              rowVersion,
              reason,
            });
          } else if (confirmOp.kind === "target" && confirmOp.targetId) {
            await targetAction.mutateAsync({
              targetId: confirmOp.targetId,
              action: "quarantine",
              reason,
            });
          }
          setConfirmOp(null);
        }}
      />
    </div>
  );
}
