import { useMemo, useState } from "react";
import { RefreshCw, Search, ShieldCheck } from "lucide-react";
import { useDriftFindings, useScanDrift, useTenants, useWaiveDrift } from "@/hooks/useControlPlaneQueries";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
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

export function DriftPage() {
  const { data: findings = [], isLoading } = useDriftFindings();
  const { data: tenants = [] } = useTenants();
  const waiveDrift = useWaiveDrift();
  const scanDrift = useScanDrift();

  const [statusFilter, setStatusFilter] = useState<string>("all");
  const [severityFilter, setSeverityFilter] = useState<string>("all");
  const [search, setSearch] = useState("");

  const tenantNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const t of tenants) {
      map.set(t.tenantId, t.slug);
    }
    return map;
  }, [tenants]);

  const filteredFindings = useMemo(() => {
    const q = search.trim().toLowerCase();
    return findings.filter((d) => {
      if (statusFilter !== "all" && d.resolutionStatus !== statusFilter) return false;
      if (severityFilter !== "all" && d.severity !== severityFilter) return false;
      if (q) {
        const tenantName = tenantNameById.get(d.tenantId)?.toLowerCase() ?? "";
        const matches =
          d.objectReference.toLowerCase().includes(q) ||
          d.tenantId.toLowerCase().includes(q) ||
          tenantName.includes(q);
        if (!matches) return false;
      }
      return true;
    });
  }, [findings, statusFilter, severityFilter, search, tenantNameById]);

  const openCount = findings.filter((f) => f.resolutionStatus === "Open").length;
  const blockingCount = findings.filter(
    (f) => f.resolutionStatus === "Open" && (f.severity === "Critical" || f.severity === "High")
  ).length;
  const waivedCount = findings.filter((f) => f.resolutionStatus === "Waived").length;

  const [waiveTargetId, setWaiveTargetId] = useState<string | null>(null);
  const [reason, setReason] = useState("");
  const [approvedBy, setApprovedBy] = useState("");
  const [expiresAt, setExpiresAt] = useState(() => {
    const d = new Date(Date.now() + 7 * 24 * 3600 * 1000);
    return d.toISOString().slice(0, 16);
  });

  const handleWaive = async () => {
    if (!waiveTargetId || !reason.trim()) return;
    await waiveDrift.mutateAsync({
      findingId: waiveTargetId,
      reason: reason.trim(),
      expiresAt: new Date(expiresAt).toISOString(),
      approvedBy: approvedBy.trim() || undefined,
    });
    setWaiveTargetId(null);
    setReason("");
    setApprovedBy("");
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-xl font-bold tracking-tight text-foreground">Schema Drift Findings</h1>
          <p className="text-xs text-muted-foreground">
            L0/L1/L2 drift detections across tenant schemas. Grant time-bound waivers with four-eyes
            approval when appropriate.
          </p>
        </div>
        <Button
          size="sm"
          disabled={scanDrift.isPending}
          onClick={() => scanDrift.mutate()}
        >
          <RefreshCw
            className={`h-3.5 w-3.5 ${scanDrift.isPending ? "animate-spin" : ""}`}
            aria-hidden="true"
          />
          {scanDrift.isPending ? "Scanning Fleet..." : "Scan Fleet for Drift"}
        </Button>
      </div>

      <div className="flex flex-wrap items-center gap-3">
        <div className="relative flex-1 min-w-[200px] max-w-xs">
          <Search className="pointer-events-none absolute left-2.5 top-2.5 h-3.5 w-3.5 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Filter by tenant or object..."
            className="pl-8 h-8 text-xs"
          />
        </div>
        <select
          aria-label="Filter by status"
          value={statusFilter}
          onChange={(e) => setStatusFilter(e.target.value)}
          className="h-8 rounded-md border border-input bg-background px-2.5 text-xs"
        >
          <option value="all">All Statuses</option>
          <option value="Open">Open</option>
          <option value="Waived">Waived</option>
          <option value="Resolved">Resolved</option>
        </select>
        <select
          aria-label="Filter by severity"
          value={severityFilter}
          onChange={(e) => setSeverityFilter(e.target.value)}
          className="h-8 rounded-md border border-input bg-background px-2.5 text-xs"
        >
          <option value="all">All Severities</option>
          <option value="Critical">Critical</option>
          <option value="High">High</option>
          <option value="Medium">Medium</option>
          <option value="Low">Low</option>
        </select>
        <div className="ml-auto flex items-center gap-3 text-xs text-muted-foreground">
          <span>Open: <strong className="text-foreground">{openCount}</strong></span>
          <span>Blocking: <strong className="text-destructive">{blockingCount}</strong></span>
          <span>Waived: <strong className="text-foreground">{waivedCount}</strong></span>
        </div>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Findings ({filteredFindings.length})</CardTitle>
          <CardDescription>Open critical/high findings block target migrations.</CardDescription>
        </CardHeader>
        <CardContent>
          {isLoading ? (
            <p className="py-8 text-center text-xs text-muted-foreground">Loading drift findings...</p>
          ) : filteredFindings.length === 0 ? (
            <p className="py-8 text-center text-xs text-muted-foreground">
              {findings.length === 0
                ? "No drift findings detected. Click \"Scan Fleet for Drift\" to check active tenants."
                : "No findings match the current filters."}
            </p>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Tenant</TableHead>
                  <TableHead>Layer</TableHead>
                  <TableHead>Severity</TableHead>
                  <TableHead>Object Reference</TableHead>
                  <TableHead>Status</TableHead>
                  <TableHead>Waiver Expires</TableHead>
                  <TableHead className="text-right">Action</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {filteredFindings.map((d) => (
                  <TableRow key={d.id}>
                    <TableCell className="font-mono text-xs">
                      {tenantNameById.get(d.tenantId) ?? d.tenantId.slice(0, 8)}
                    </TableCell>
                    <TableCell>{d.layer}</TableCell>
                    <TableCell>
                      <StatusBadge status={d.severity} />
                    </TableCell>
                    <TableCell className="font-mono text-xs">{d.objectReference}</TableCell>
                    <TableCell>
                      <StatusBadge status={d.resolutionStatus} />
                    </TableCell>
                    <TableCell className="text-muted-foreground">
                      {d.waiverExpiresAt ? new Date(d.waiverExpiresAt).toLocaleString() : "—"}
                    </TableCell>
                    <TableCell className="text-right">
                      {d.resolutionStatus === "Open" && (
                        <Button
                          size="sm"
                          variant="outline"
                          onClick={() => setWaiveTargetId(d.id)}
                        >
                          <ShieldCheck className="h-3.5 w-3.5" aria-hidden="true" />
                          Waive
                        </Button>
                      )}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>

      <Dialog open={Boolean(waiveTargetId)} onOpenChange={(o) => !o && setWaiveTargetId(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Grant Time-Bound Drift Waiver</DialogTitle>
            <DialogDescription>
              Waiving a drift finding allows migrations to proceed until the expiration timestamp.
            </DialogDescription>
          </DialogHeader>

          <div className="space-y-3">
            <div className="space-y-1">
              <label htmlFor="waive-reason" className="block text-xs font-medium">
                Justification Reason
              </label>
              <Textarea
                id="waive-reason"
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                placeholder="Explain why this drift is safe to waive..."
              />
            </div>

            <div className="space-y-1">
              <label htmlFor="waive-expires" className="block text-xs font-medium">
                Waiver Expires At
              </label>
              <Input
                id="waive-expires"
                type="datetime-local"
                value={expiresAt}
                onChange={(e) => setExpiresAt(e.target.value)}
              />
            </div>

            <div className="space-y-1">
              <label htmlFor="waive-approver" className="block text-xs font-medium">
                Second Approver (required)
              </label>
              <select
                id="waive-approver"
                required
                value={approvedBy}
                onChange={(e) => setApprovedBy(e.target.value)}
                className="h-9 w-full rounded-md border border-input bg-background px-3 text-xs"
              >
                <option value="">Select second approver...</option>
                <option value="ops-lead">ops-lead</option>
                <option value="sre-oncall">sre-oncall</option>
                <option value="platform-admin">platform-admin</option>
                <option value="db-owner">db-owner</option>
              </select>
            </div>
          </div>

          <DialogFooter>
            <Button variant="outline" onClick={() => setWaiveTargetId(null)}>
              Cancel
            </Button>
            <Button
              disabled={!reason.trim() || !approvedBy.trim() || waiveDrift.isPending}
              onClick={() => void handleWaive()}
            >
              {waiveDrift.isPending ? "Granting..." : "Grant Waiver"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
