import { useState } from "react";
import { Link } from "@tanstack/react-router";
import { AlertTriangle, Database, Play, Server, ShieldAlert, ShieldCheck } from "lucide-react";
import { Bar, BarChart, CartesianGrid, XAxis, YAxis } from "recharts";
import {
  useAuditEvents,
  useDriftFindings,
  useHosts,
  useKillSwitch,
  useRuns,
  useSetKillSwitch,
  useTenants,
} from "@/hooks/useControlPlaneQueries";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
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

const hostChartConfig: ChartConfig = {
  maxConcurrent: { label: "Max Concurrent", color: "#2563EB" },
  connectionBudget: { label: "Connection Budget", color: "#93C5FD" },
};

export function OverviewPage() {
  const [killDialogOpen, setKillDialogOpen] = useState(false);

  const { data: killSwitch } = useKillSwitch();
  const setKillSwitch = useSetKillSwitch();
  const { data: runs = [] } = useRuns();
  const { data: hosts = [] } = useHosts();
  const { data: drift = [] } = useDriftFindings();
  const { data: tenants = [] } = useTenants();
  const { data: audit = [] } = useAuditEvents();

  const activeRuns = runs.filter(
    (r) =>
      r.status !== "Completed" &&
      r.status !== "CompletedWithExceptions" &&
      r.status !== "Aborted"
  );
  const pausedHosts = hosts.filter((h) => h.paused);
  const openDrift = drift.filter((d) => d.resolutionStatus === "Open");

  const hostChartData = hosts.map((h) => ({
    hostKey: h.hostKey,
    maxConcurrent: h.maxConcurrentMigrations,
    connectionBudget: h.connectionBudget,
  }));

  return (
    <div className="space-y-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <h1 className="text-xl font-bold tracking-tight text-foreground">
            Control Plane Overview
          </h1>
          <p className="text-xs text-muted-foreground">
            Fleet-wide PostgreSQL migration orchestration, safety gates, and host capacity.
          </p>
        </div>

        <Button
          variant={killSwitch?.active ? "default" : "destructive"}
          onClick={() => setKillDialogOpen(true)}
        >
          {killSwitch?.active ? (
            <>
              <ShieldCheck className="h-4 w-4" aria-hidden="true" />
              Deactivate Kill Switch
            </>
          ) : (
            <>
              <ShieldAlert className="h-4 w-4" aria-hidden="true" />
              Activate Kill Switch
            </>
          )}
        </Button>
      </div>

      {killSwitch?.active && (
        <div
          role="alert"
          className="flex flex-col gap-1 rounded-lg border border-red-300 bg-red-50 p-4 text-xs text-[#991B1B] dark:border-red-800/60 dark:bg-red-950/50 dark:text-red-200"
        >
          <div className="flex items-center gap-2 font-semibold">
            <ShieldAlert className="h-4 w-4" aria-hidden="true" />
            <span>Global Kill Switch is ACTIVE — workers will not claim new targets.</span>
          </div>
          <div>
            Reason: <span className="font-medium">{killSwitch.reason || "No reason provided"}</span>{" "}
            {killSwitch.updatedBy && <span>(by {killSwitch.updatedBy})</span>}
          </div>
        </div>
      )}

      {/* KPI Strip */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <Card>
          <CardHeader className="flex flex-row items-center justify-between pb-1">
            <CardTitle>Active Runs</CardTitle>
            <Play className="h-4 w-4 text-[#2563EB]" aria-hidden="true" />
          </CardHeader>
          <CardContent>
            <div className="text-2xl font-bold text-foreground">{activeRuns.length}</div>
            <p className="text-[11px] text-muted-foreground">{runs.length} total recorded runs</p>
          </CardContent>
        </Card>

        <Card>
          <CardHeader className="flex flex-row items-center justify-between pb-1">
            <CardTitle>DB Hosts</CardTitle>
            <Server className="h-4 w-4 text-[#2563EB]" aria-hidden="true" />
          </CardHeader>
          <CardContent>
            <div className="text-2xl font-bold text-foreground">
              {hosts.length - pausedHosts.length} / {hosts.length}
            </div>
            <p className="text-[11px] text-muted-foreground">{pausedHosts.length} paused hosts</p>
          </CardContent>
        </Card>

        <Card>
          <CardHeader className="flex flex-row items-center justify-between pb-1">
            <CardTitle>Open Drift Findings</CardTitle>
            <AlertTriangle className="h-4 w-4 text-[#EA580C]" aria-hidden="true" />
          </CardHeader>
          <CardContent>
            <div className="text-2xl font-bold text-foreground">{openDrift.length}</div>
            <p className="text-[11px] text-muted-foreground">{drift.length} total findings</p>
          </CardContent>
        </Card>

        <Card>
          <CardHeader className="flex flex-row items-center justify-between pb-1">
            <CardTitle>Registered Tenants</CardTitle>
            <Database className="h-4 w-4 text-[#2563EB]" aria-hidden="true" />
          </CardHeader>
          <CardContent>
            <div className="text-2xl font-bold text-foreground">{tenants.length}</div>
            <p className="text-[11px] text-muted-foreground">Fleet inventory</p>
          </CardContent>
        </Card>
      </div>

      {/* Charts + Recent Runs */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>Host Concurrency & Connection Budgets</CardTitle>
            <CardDescription>
              Configured per-host migration concurrency limits and connection pools.
            </CardDescription>
          </CardHeader>
          <CardContent>
            {hostChartData.length === 0 ? (
              <div className="flex h-52 items-center justify-center text-xs text-[#475569]">
                No database hosts registered yet.
              </div>
            ) : (
              <ChartContainer config={hostChartConfig} className="h-52">
                <BarChart data={hostChartData}>
                  <CartesianGrid strokeDasharray="3 3" stroke="var(--tf-border)" />
                  <XAxis dataKey="hostKey" tick={{ fill: "var(--tf-muted-foreground)", fontSize: 11 }} />
                  <YAxis tick={{ fill: "var(--tf-muted-foreground)", fontSize: 11 }} />
                  <ChartTooltip />
                  <Bar
                    dataKey="maxConcurrent"
                    name="Max Concurrent"
                    fill="#2563EB"
                    radius={[4, 4, 0, 0]}
                  />
                  <Bar
                    dataKey="connectionBudget"
                    name="Connection Budget"
                    fill="#93C5FD"
                    radius={[4, 4, 0, 0]}
                  />
                </BarChart>
              </ChartContainer>
            )}
          </CardContent>
        </Card>

        <Card>
          <CardHeader className="flex flex-row items-center justify-between">
            <div>
              <CardTitle>Recent Migration Runs</CardTitle>
              <CardDescription>Latest fleet rollout executions.</CardDescription>
            </div>
            <Link to="/runs" className="text-xs font-medium text-primary hover:underline">
              View all
            </Link>
          </CardHeader>
          <CardContent>
            {runs.length === 0 ? (
              <div className="flex h-52 items-center justify-center text-xs text-muted-foreground">
                No migration runs created yet.
              </div>
            ) : (
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>Run</TableHead>
                    <TableHead>Status</TableHead>
                    <TableHead>Progress</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {runs.slice(0, 5).map((r) => (
                    <TableRow key={r.runId}>
                      <TableCell className="font-mono">
                        <Link
                          to="/runs/$runId"
                          params={{ runId: r.runId }}
                          className="text-primary hover:underline"
                        >
                          {r.runId.slice(0, 8)}
                        </Link>
                      </TableCell>
                      <TableCell>
                        <StatusBadge status={r.status} />
                      </TableCell>
                      <TableCell>
                        {r.succeededTargets} / {r.totalTargets} succeeded
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            )}
          </CardContent>
        </Card>
      </div>

      {/* Recent Audit Events */}
      <Card>
        <CardHeader className="flex flex-row items-center justify-between">
          <div>
            <CardTitle>Recent Audit Events</CardTitle>
            <CardDescription>Append-only record of operator and system actions.</CardDescription>
          </div>
          <Link to="/audit" className="text-xs font-medium text-primary hover:underline">
            Full audit log
          </Link>
        </CardHeader>
        <CardContent>
          {audit.length === 0 ? (
            <p className="py-6 text-center text-xs text-muted-foreground">No audit events recorded.</p>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Time</TableHead>
                  <TableHead>Actor</TableHead>
                  <TableHead>Action</TableHead>
                  <TableHead>Subject</TableHead>
                  <TableHead>Reason</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {audit.slice(0, 8).map((ev) => (
                  <TableRow key={ev.id}>
                    <TableCell className="whitespace-nowrap text-muted-foreground">
                      {new Date(ev.occurredAt).toLocaleString()}
                    </TableCell>
                    <TableCell>
                      <span className="font-medium">{ev.actorId}</span>{" "}
                      <span className="text-muted-foreground">({ev.actorRole})</span>
                    </TableCell>
                    <TableCell className="font-medium">{ev.action}</TableCell>
                    <TableCell className="font-mono text-[11px]">
                      {ev.subjectType}:{ev.subjectId.slice(0, 8)}
                    </TableCell>
                    <TableCell className="text-muted-foreground">{ev.reason ?? "—"}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>

      <ConfirmReasonDialog
        open={killDialogOpen}
        onOpenChange={setKillDialogOpen}
        title={killSwitch?.active ? "Deactivate Global Kill Switch" : "Activate Global Kill Switch"}
        description={
          killSwitch?.active
            ? "Resumes worker claim loops across the fleet."
            : "Immediately halts new target claims across all workers."
        }
        confirmLabel={killSwitch?.active ? "Deactivate" : "Activate Kill Switch"}
        variant={killSwitch?.active ? "default" : "destructive"}
        isSubmitting={setKillSwitch.isPending}
        onConfirm={async (reason) => {
          await setKillSwitch.mutateAsync({ active: !killSwitch?.active, reason });
        }}
      />
    </div>
  );
}
