import { useState } from "react";
import { AlertCircle, AlertTriangle, CheckCircle2, Loader2, Plug, Plus, Trash2 } from "lucide-react";
import {
  useCheckTenantConnection,
  useDeleteTenant,
  useHosts,
  useRegisterTenant,
  useTenants,
  type CheckTenantConnectionResponse,
} from "@/hooks/useControlPlaneQueries";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/badge";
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

export function TenantsPage() {
  const { data: tenants = [], isLoading } = useTenants();
  const { data: hosts = [] } = useHosts();
  const registerTenant = useRegisterTenant();
  const deleteTenant = useDeleteTenant();
  const checkConnection = useCheckTenantConnection();
  const [search, setSearch] = useState("");
  const [registerOpen, setRegisterOpen] = useState(false);
  const [slug, setSlug] = useState("");
  const [tier, setTier] = useState<"Standard" | "Enterprise" | "Internal">("Standard");
  const [isolationMode, setIsolationMode] = useState<"SchemaPerTenant" | "DatabasePerTenant">("SchemaPerTenant");
  const [hostKey, setHostKey] = useState("");
  const [schemaName, setSchemaName] = useState("");
  const [connectionRef, setConnectionRef] = useState("");
  const [connectionCheck, setConnectionCheck] = useState<CheckTenantConnectionResponse | null>(null);

  const effectiveHostKey = hostKey || hosts[0]?.hostKey || "";
  const effectiveSchema =
    isolationMode === "SchemaPerTenant"
      ? schemaName.trim() || (slug.trim() ? `tenant_${slug.trim().replaceAll("-", "_")}` : "")
      : "";

  const resetConnectionCheck = () => {
    setConnectionCheck(null);
    checkConnection.reset();
  };

  const handleCheckConnection = async () => {
    if (!connectionRef.trim()) return;
    if (isolationMode === "SchemaPerTenant" && !effectiveSchema) return;
    setConnectionCheck(null);
    try {
      const result = await checkConnection.mutateAsync({
        connectionRef: connectionRef.trim(),
        isolationMode,
        schemaName: isolationMode === "SchemaPerTenant" ? effectiveSchema : null,
      });
      setConnectionCheck(result);
    } catch {
      // Toast error is handled by useCheckTenantConnection
    }
  };

  const handleRegister = async () => {
    if (!slug.trim() || !effectiveHostKey || !connectionRef.trim()) return;
    await registerTenant.mutateAsync({
      slug: slug.trim(),
      tier,
      isolationMode,
      hostKey: effectiveHostKey,
      connectionRef: connectionRef.trim(),
      schemaName: isolationMode === "SchemaPerTenant" ? effectiveSchema : null,
    });
    setSlug("");
    setSchemaName("");
    setConnectionRef("");
    resetConnectionCheck();
    setRegisterOpen(false);
  };

  const filtered = tenants.filter(
    (t) =>
      t.slug.toLowerCase().includes(search.toLowerCase()) ||
      t.hostKey.toLowerCase().includes(search.toLowerCase()) ||
      (t.schemaName ?? "").toLowerCase().includes(search.toLowerCase())
  );

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold tracking-tight text-foreground">Tenant Fleet</h1>
          <p className="text-xs text-muted-foreground">
            Inventory of tenant schemas and databases. Secret references are never exposed in responses.
          </p>
        </div>
        <Button onClick={() => setRegisterOpen(true)}>
          <Plus className="h-4 w-4" aria-hidden="true" />
          Register Tenant
        </Button>
      </div>

      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <CardTitle>Tenants ({filtered.length})</CardTitle>
            <CardDescription>Isolation mode, host placement, and applied sequence.</CardDescription>
          </div>
          <Input
            placeholder="Search slug, host, or schema..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            className="h-8 w-full sm:w-64"
          />
        </CardHeader>
        <CardContent>
          {isLoading ? (
            <p className="py-8 text-center text-xs text-muted-foreground">Loading tenants...</p>
          ) : filtered.length === 0 ? (
            <p className="py-8 text-center text-xs text-muted-foreground">No matching tenants found.</p>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Slug</TableHead>
                  <TableHead>Tier</TableHead>
                  <TableHead>Isolation</TableHead>
                  <TableHead>Status</TableHead>
                  <TableHead>Host</TableHead>
                  <TableHead>Schema</TableHead>
                  <TableHead>Last Seq</TableHead>
                  <TableHead className="text-right">Action</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {filtered.map((t) => (
                  <TableRow key={t.tenantId}>
                    <TableCell className="font-medium">{t.slug}</TableCell>
                    <TableCell>
                      <Badge variant="outline">{t.tier}</Badge>
                    </TableCell>
                    <TableCell>{t.isolationMode}</TableCell>
                    <TableCell>
                      <StatusBadge status={t.status} />
                    </TableCell>
                    <TableCell className="font-mono text-muted-foreground">{t.hostKey}</TableCell>
                    <TableCell className="font-mono">{t.schemaName ?? "—"}</TableCell>
                    <TableCell className="font-mono">{t.lastAppliedSequence ?? "—"}</TableCell>
                    <TableCell className="text-right">
                      <Button
                        size="sm"
                        variant="ghost"
                        className="text-destructive hover:text-destructive"
                        disabled={deleteTenant.isPending}
                        onClick={() => void deleteTenant.mutateAsync(t.tenantId)}
                        title={`Remove ${t.slug}`}
                      >
                        <Trash2 className="h-3.5 w-3.5" aria-hidden="true" />
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>

      <Dialog
        open={registerOpen}
        onOpenChange={(open) => {
          setRegisterOpen(open);
          if (!open) resetConnectionCheck();
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Register Tenant</DialogTitle>
            <DialogDescription>
              Onboard a tenant schema or database onto a registered PostgreSQL host using a secret reference.
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-3 py-2">
            <div className="grid grid-cols-2 gap-3">
              <div className="space-y-1.5">
                <label htmlFor="tenant-slug" className="block text-xs font-medium text-foreground">
                  Tenant Slug
                </label>
                <Input
                  id="tenant-slug"
                  placeholder="stark-ind"
                  value={slug}
                  onChange={(e) => {
                    setSlug(e.target.value);
                    resetConnectionCheck();
                  }}
                />
              </div>
              <div className="space-y-1.5">
                <label className="block text-xs font-medium text-foreground">Tier</label>
                <Select value={tier} onValueChange={(v) => setTier(v as typeof tier)}>
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Standard">Standard</SelectItem>
                    <SelectItem value="Enterprise">Enterprise</SelectItem>
                    <SelectItem value="Internal">Internal</SelectItem>
                  </SelectContent>
                </Select>
              </div>
            </div>

            <div className="grid grid-cols-2 gap-3">
              <div className="space-y-1.5">
                <label className="block text-xs font-medium text-foreground">Isolation Mode</label>
                <Select
                  value={isolationMode}
                  onValueChange={(v) => {
                    setIsolationMode(v as typeof isolationMode);
                    resetConnectionCheck();
                  }}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="SchemaPerTenant">SchemaPerTenant</SelectItem>
                    <SelectItem value="DatabasePerTenant">DatabasePerTenant</SelectItem>
                  </SelectContent>
                </Select>
              </div>
              <div className="space-y-1.5">
                <label className="block text-xs font-medium text-foreground">Host</label>
                <Select value={effectiveHostKey} onValueChange={setHostKey}>
                  <SelectTrigger>
                    <SelectValue placeholder="Select host..." />
                  </SelectTrigger>
                  <SelectContent>
                    {hosts.map((h) => (
                      <SelectItem key={h.hostKey} value={h.hostKey}>
                        {h.hostKey}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            </div>

            {isolationMode === "SchemaPerTenant" && (
              <div className="space-y-1.5">
                <label htmlFor="tenant-schema" className="block text-xs font-medium text-foreground">
                  Schema Name
                </label>
                <Input
                  id="tenant-schema"
                  placeholder={slug.trim() ? `tenant_${slug.trim().replaceAll("-", "_")}` : "tenant_stark_ind"}
                  value={schemaName}
                  onChange={(e) => {
                    setSchemaName(e.target.value);
                    resetConnectionCheck();
                  }}
                />
              </div>
            )}

            <div className="space-y-1.5">
              <label htmlFor="tenant-conn-ref" className="block text-xs font-medium text-foreground">
                Secret Connection Reference
              </label>
              <div className="flex gap-2">
                <Input
                  id="tenant-conn-ref"
                  placeholder="kv://tenantforge/pg-us-east-1/stark-ind"
                  value={connectionRef}
                  onChange={(e) => {
                    setConnectionRef(e.target.value);
                    resetConnectionCheck();
                  }}
                />
                <Button
                  type="button"
                  variant="outline"
                  disabled={
                    !connectionRef.trim() ||
                    (isolationMode === "SchemaPerTenant" && !effectiveSchema) ||
                    checkConnection.isPending
                  }
                  onClick={() => void handleCheckConnection()}
                >
                  {checkConnection.isPending ? (
                    <Loader2 className="h-4 w-4 animate-spin" aria-hidden="true" />
                  ) : (
                    <Plug className="h-4 w-4" aria-hidden="true" />
                  )}
                  {checkConnection.isPending ? "Checking..." : "Check Connection"}
                </Button>
              </div>
              {connectionCheck && (
                <div
                  className={
                    !connectionCheck.reachable
                      ? "mt-2 flex items-start gap-2 rounded-md border border-destructive/30 bg-destructive/10 p-2.5 text-xs text-destructive"
                      : connectionCheck.schemaExists === false
                        ? "mt-2 flex items-start gap-2 rounded-md border border-amber-500/30 bg-amber-500/10 p-2.5 text-xs text-amber-800 dark:text-amber-300"
                        : "mt-2 flex items-start gap-2 rounded-md border border-emerald-500/30 bg-emerald-500/10 p-2.5 text-xs text-emerald-700 dark:text-emerald-300"
                  }
                >
                  {!connectionCheck.reachable ? (
                    <AlertCircle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
                  ) : connectionCheck.schemaExists === false ? (
                    <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
                  ) : (
                    <CheckCircle2 className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
                  )}
                  <div className="space-y-0.5">
                    {connectionCheck.reachable ? (
                      <>
                        <p className="font-medium">
                          Connected
                          {connectionCheck.latencyMs !== null ? ` (${connectionCheck.latencyMs} ms)` : ""}
                          {connectionCheck.serverVersion ? ` • PostgreSQL ${connectionCheck.serverVersion}` : ""}
                        </p>
                        {connectionCheck.schemaExists !== null && (
                          <p className="text-[11px] opacity-90">
                            {connectionCheck.schemaExists
                              ? `Schema '${effectiveSchema}' exists.`
                              : `Schema '${effectiveSchema}' was not found yet (advisory).`}
                          </p>
                        )}
                      </>
                    ) : (
                      <p className="font-medium">
                        {connectionCheck.sanitizedError ?? "Database connection check failed."}
                      </p>
                    )}
                  </div>
                </div>
              )}
            </div>
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setRegisterOpen(false)}>
              Cancel
            </Button>
            <Button
              disabled={
                !slug.trim() ||
                !effectiveHostKey ||
                !connectionRef.trim() ||
                (isolationMode === "SchemaPerTenant" && !effectiveSchema) ||
                registerTenant.isPending
              }
              onClick={() => void handleRegister()}
            >
              {registerTenant.isPending ? "Registering..." : "Register Tenant"}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
