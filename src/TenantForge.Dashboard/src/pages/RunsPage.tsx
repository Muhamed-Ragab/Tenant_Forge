import { useState } from "react";
import { Link } from "@tanstack/react-router";
import { Plus } from "lucide-react";
import {
  useCreateRun,
  useDriftFindings,
  useHosts,
  usePlanDetail,
  usePlans,
  useRuns,
  useTenants,
} from "@/hooks/useControlPlaneQueries";
import { FleetImpactDiff, PlanStepsPreview } from "@/components/PlanSqlPreview";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { StatusBadge } from "@/components/StatusBadge";

export function RunsPage() {
  const { data: runs = [], isLoading } = useRuns();
  const { data: plans = [] } = usePlans();
  const { data: tenants = [] } = useTenants();
  const { data: hosts = [] } = useHosts();
  const { data: driftFindings = [] } = useDriftFindings();
  const createRun = useCreateRun();

  const [createOpen, setCreateOpen] = useState(false);
  const [selectedPlanId, setSelectedPlanId] = useState("");
  const { data: selectedPlanDetail, isLoading: planDetailLoading } = usePlanDetail(
    selectedPlanId || undefined
  );
  const [maxParallelism, setMaxParallelism] = useState(5);
  const [includeNewTenants, setIncludeNewTenants] = useState(false);

  const handleCreate = async () => {
    if (!selectedPlanId) return;
    await createRun.mutateAsync({
      planId: selectedPlanId,
      maxParallelism,
      includeNewTenants,
    });
    setCreateOpen(false);
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div>
          <h1 className="text-xl font-bold tracking-tight text-foreground">Migration Runs</h1>
          <p className="text-xs text-muted-foreground">
            Monitor canary rings, batch progress, and intervene with ETag-fenced controls.
          </p>
        </div>

        <Button onClick={() => setCreateOpen(true)}>
          <Plus className="h-4 w-4" aria-hidden="true" />
          Start Migration Run
        </Button>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Run History</CardTitle>
          <CardDescription>Click any run ID to inspect targets and live SSE events.</CardDescription>
        </CardHeader>
        <CardContent>
          {isLoading ? (
            <p className="py-8 text-center text-xs text-muted-foreground">Loading runs...</p>
          ) : runs.length === 0 ? (
            <p className="py-8 text-center text-xs text-muted-foreground">
              No migration runs found. Publish a plan and start a run.
            </p>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Run ID</TableHead>
                  <TableHead>Plan ID</TableHead>
                  <TableHead>Status</TableHead>
                  <TableHead>Targets</TableHead>
                  <TableHead>Failures / Drift</TableHead>
                  <TableHead>Parallelism</TableHead>
                  <TableHead>Created</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {runs.map((r) => (
                  <TableRow key={r.runId}>
                    <TableCell className="font-mono">
                      <Link
                        to="/runs/$runId"
                        params={{ runId: r.runId }}
                        className="font-medium text-primary hover:underline"
                      >
                        {r.runId.slice(0, 8)}
                      </Link>
                    </TableCell>
                    <TableCell className="font-mono text-muted-foreground">
                      {r.planId.slice(0, 8)}
                    </TableCell>
                    <TableCell>
                      <StatusBadge status={r.status} />
                    </TableCell>
                    <TableCell>
                      {r.succeededTargets} / {r.totalTargets} succeeded
                    </TableCell>
                    <TableCell>
                      <span className="text-red-700 dark:text-red-400">{r.failedTargets} failed</span>
                      {" · "}
                      <span className="text-orange-700 dark:text-orange-400">
                        {r.blockedByDriftTargets} drift
                      </span>
                      {" · "}
                      <span className="text-muted-foreground">{r.quarantinedTargets} quar.</span>
                    </TableCell>
                    <TableCell>{r.maxParallelism}</TableCell>
                    <TableCell className="text-muted-foreground">
                      {new Date(r.createdAt).toLocaleString()}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>

      <Dialog open={createOpen} onOpenChange={setCreateOpen}>
        <DialogContent className="max-h-[90vh] max-w-2xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>Start Migration Run</DialogTitle>
            <DialogDescription>
              Select an immutable published plan to preview SQL steps, fleet impact diff, and start rollout.
            </DialogDescription>
          </DialogHeader>

          <div className="space-y-4">
            <div className="space-y-1.5">
              <label className="block text-xs font-medium text-foreground">Migration Plan</label>
              <Select value={selectedPlanId} onValueChange={setSelectedPlanId}>
                <SelectTrigger>
                  <SelectValue placeholder="Select a published plan..." />
                </SelectTrigger>
                <SelectContent>
                  {plans.map((p) => (
                    <SelectItem key={p.planId} value={p.planId}>
                      v{p.version} (seq {p.sequence} · {p.phase})
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>

            <div className="space-y-1.5">
              <label htmlFor="max-parallelism" className="block text-xs font-medium text-foreground">
                Max Parallelism
              </label>
              <Input
                id="max-parallelism"
                type="number"
                min={1}
                max={100}
                value={maxParallelism}
                onChange={(e) => {
                  const val = Number.parseInt(e.target.value, 10);
                  setMaxParallelism(Number.isNaN(val) ? 0 : val);
                }}
              />
            </div>

            <label className="flex cursor-pointer items-center gap-2 text-xs text-foreground">
              <Checkbox
                checked={includeNewTenants}
                onCheckedChange={(checked) => setIncludeNewTenants(checked === true)}
              />
              Include newly onboarded tenants automatically
            </label>
            {tenants.length === 0 && (
              <p className="rounded-md border border-amber-500/40 bg-amber-500/10 px-3 py-2 text-xs text-amber-700 dark:text-amber-300">
                No tenants are registered in the fleet. Register at least one tenant before starting a migration run.
              </p>
            )}

            {selectedPlanId && (
              <div className="space-y-4 rounded-lg border border-border bg-card/50 p-3">
                {planDetailLoading ? (
                  <p className="py-4 text-center text-xs text-muted-foreground">
                    Loading plan SQL &amp; fleet impact diff...
                  </p>
                ) : selectedPlanDetail ? (
                  <>
                    <PlanStepsPreview manifest={selectedPlanDetail.manifest} />
                    {tenants.length > 0 && (
                      <FleetImpactDiff
                        planSequence={Number(selectedPlanDetail.sequence)}
                        tenants={tenants}
                        hosts={hosts}
                        driftFindings={driftFindings}
                      />
                    )}
                  </>
                ) : null}
              </div>
            )}
          </div>

          <DialogFooter>
            <Button variant="outline" onClick={() => setCreateOpen(false)}>
              Cancel
            </Button>
            <Button
              disabled={
                !selectedPlanId ||
                tenants.length === 0 ||
                maxParallelism < 1 ||
                maxParallelism > 100 ||
                createRun.isPending
              }
              onClick={() => void handleCreate()}
            >
              {createRun.isPending ? "Creating..." : "Start Run"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
