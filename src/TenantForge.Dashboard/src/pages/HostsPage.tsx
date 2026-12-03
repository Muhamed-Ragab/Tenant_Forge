import { useState } from "react";
import { Pause, Play, Plus, Trash2 } from "lucide-react";
import { useDeleteHost, useHostAction, useHosts, useRegisterHost } from "@/hooks/useControlPlaneQueries";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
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
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { StatusBadge } from "@/components/StatusBadge";
import { ConfirmReasonDialog } from "@/components/ConfirmReasonDialog";

export function HostsPage() {
  const { data: hosts = [], isLoading } = useHosts();
  const hostAction = useHostAction();
  const registerHost = useRegisterHost();
  const deleteHost = useDeleteHost();
  const [pauseHostKey, setPauseHostKey] = useState<string | null>(null);
  const [registerOpen, setRegisterOpen] = useState(false);
  const [hostKey, setHostKey] = useState("");
  const [maxConcurrent, setMaxConcurrent] = useState(4);
  const [connectionBudget, setConnectionBudget] = useState(20);

  const handleRegister = async () => {
    if (!hostKey.trim()) return;
    await registerHost.mutateAsync({
      hostKey: hostKey.trim(),
      maxConcurrentMigrations: maxConcurrent,
      connectionBudget,
    });
    setHostKey("");
    setRegisterOpen(false);
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold tracking-tight text-foreground">Database Hosts</h1>
          <p className="text-xs text-muted-foreground">
            Per-host concurrency caps, connection budgets, and emergency host-level pause controls.
          </p>
        </div>
        <Button onClick={() => setRegisterOpen(true)}>
          <Plus className="h-4 w-4" aria-hidden="true" />
          Register Host
        </Button>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Registered PostgreSQL Hosts ({hosts.length})</CardTitle>
          <CardDescription>
            Pausing a host stops workers from claiming any targets located on that host.
          </CardDescription>
        </CardHeader>
        <CardContent>
          {isLoading ? (
            <p className="py-8 text-center text-xs text-muted-foreground">Loading hosts...</p>
          ) : hosts.length === 0 ? (
            <p className="py-8 text-center text-xs text-muted-foreground">No database hosts registered.</p>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Host Key</TableHead>
                  <TableHead>Status</TableHead>
                  <TableHead>Max Concurrent</TableHead>
                  <TableHead>Connection Budget</TableHead>
                  <TableHead>Pause Reason</TableHead>
                  <TableHead className="text-right">Action</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {hosts.map((h) => (
                  <TableRow key={h.hostKey}>
                    <TableCell className="font-mono font-medium">{h.hostKey}</TableCell>
                    <TableCell>
                      <StatusBadge status={h.paused ? "Paused" : "Active"} />
                    </TableCell>
                    <TableCell>{h.maxConcurrentMigrations}</TableCell>
                    <TableCell>{h.connectionBudget}</TableCell>
                    <TableCell className="text-muted-foreground">{h.pauseReason ?? "—"}</TableCell>
                    <TableCell className="text-right">
                      <div className="inline-flex items-center gap-1.5">
                        {h.paused ? (
                          <Button
                            size="sm"
                            variant="outline"
                            disabled={hostAction.isPending}
                            onClick={() =>
                              hostAction.mutate({ hostKey: h.hostKey, action: "resume" })
                            }
                          >
                            <Play className="h-3.5 w-3.5" aria-hidden="true" />
                            Resume
                          </Button>
                        ) : (
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={() => setPauseHostKey(h.hostKey)}
                          >
                            <Pause className="h-3.5 w-3.5" aria-hidden="true" />
                            Pause
                          </Button>
                        )}
                        <Button
                          size="sm"
                          variant="ghost"
                          className="text-destructive hover:text-destructive"
                          disabled={deleteHost.isPending}
                          onClick={() => void deleteHost.mutateAsync(h.hostKey)}
                          title={`Remove ${h.hostKey}`}
                        >
                          <Trash2 className="h-3.5 w-3.5" aria-hidden="true" />
                        </Button>
                      </div>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>

      <ConfirmReasonDialog
        open={Boolean(pauseHostKey)}
        onOpenChange={(o) => !o && setPauseHostKey(null)}
        title={`Pause Host ${pauseHostKey ?? ""}`}
        description="Workers will stop claiming new targets on this host until resumed."
        confirmLabel="Pause Host"
        variant="accent"
        isSubmitting={hostAction.isPending}
        onConfirm={async (reason) => {
          if (!pauseHostKey) return;
          await hostAction.mutateAsync({ hostKey: pauseHostKey, action: "pause", reason });
          setPauseHostKey(null);
        }}
      />

      <Dialog open={registerOpen} onOpenChange={setRegisterOpen}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Register PostgreSQL Host</DialogTitle>
            <DialogDescription>
              Configure per-host concurrency and connection budgets for tenant migration workers.
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-4 py-2">
            <div className="space-y-1.5">
              <label htmlFor="host-key" className="block text-xs font-medium text-foreground">
                Host Key
              </label>
              <Input
                id="host-key"
                placeholder="pg-us-west-2"
                value={hostKey}
                onChange={(e) => setHostKey(e.target.value)}
              />
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div className="space-y-1.5">
                <label htmlFor="host-max-conc" className="block text-xs font-medium text-foreground">
                  Max Concurrent Migrations
                </label>
                <Input
                  id="host-max-conc"
                  type="number"
                  min={1}
                  max={50}
                  value={maxConcurrent}
                  onChange={(e) => setMaxConcurrent(Number.parseInt(e.target.value, 10) || 1)}
                />
              </div>
              <div className="space-y-1.5">
                <label htmlFor="host-conn-budget" className="block text-xs font-medium text-foreground">
                  Connection Budget
                </label>
                <Input
                  id="host-conn-budget"
                  type="number"
                  min={1}
                  max={500}
                  value={connectionBudget}
                  onChange={(e) => setConnectionBudget(Number.parseInt(e.target.value, 10) || 1)}
                />
              </div>
            </div>
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setRegisterOpen(false)}>
              Cancel
            </Button>
            <Button
              disabled={!hostKey.trim() || maxConcurrent < 1 || connectionBudget < 1 || registerHost.isPending}
              onClick={() => void handleRegister()}
            >
              {registerHost.isPending ? "Registering..." : "Register Host"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
