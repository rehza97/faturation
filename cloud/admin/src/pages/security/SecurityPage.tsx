import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { authApi } from "@/services/api/auth";
import { securityApi } from "@/services/api/admin";

function TwoFactorCard() {
  const { user, refreshUser } = useAuth();
  const [setup, setSetup] = useState<{ secret: string; otpauth_uri: string } | null>(null);
  const [code, setCode] = useState("");
  const [recovery, setRecovery] = useState<string[] | null>(null);
  const [error, setError] = useState("");
  return (
    <Card>
      <CardHeader><CardTitle>Two-factor authentication {user?.totp_enabled && <Badge>enabled</Badge>}</CardTitle></CardHeader>
      <CardContent className="space-y-3">
        {recovery ? (
          <div><p className="text-sm">Save these recovery codes now. Each works once and they will not be shown again.</p><pre className="mt-2 rounded bg-muted p-3 text-sm">{recovery.join("\n")}</pre></div>
        ) : user?.totp_enabled ? (
          <p className="text-sm text-muted-foreground">Enabled. Sign-in needs your authenticator code or a recovery code.</p>
        ) : setup ? (
          <>
            <p className="text-sm">Add this key to your authenticator app, then enter the 6-digit code.</p>
            <code className="block break-all rounded bg-muted p-2 text-sm">{setup.secret}</code>
            <div className="flex gap-2 max-w-xs"><Input placeholder="123456" value={code} onChange={(e) => setCode(e.target.value)} />
              <Button onClick={async () => { try { setRecovery((await authApi.mfaEnable(code)).recovery_codes); await refreshUser(); } catch { setError("Invalid code"); } }}>Enable</Button></div>
            {error && <p className="text-sm text-destructive">{error}</p>}
          </>
        ) : <Button onClick={async () => setSetup(await authApi.mfaSetup())}>Set up 2FA</Button>}
      </CardContent>
    </Card>
  );
}

export default function SecurityPage() {
  const policy = useQuery({ queryKey: ["policy"], queryFn: securityApi.policy });
  const logins = useQuery({ queryKey: ["logins"], queryFn: () => securityApi.logins() });
  return (
    <div className="space-y-6">
      <PageHeader title="Security" description="Two-factor, sign-in history and access policy." />
      <TwoFactorCard />
      <Card><CardHeader><CardTitle>Policy</CardTitle></CardHeader><CardContent className="text-sm">
        2FA required: {String(policy.data?.require_2fa ?? false)}<br />IP allow-list: {policy.data?.ip_allowlist.join(", ") || "none (any address)"}
      </CardContent></Card>
      <Table>
        <TableHeader><TableRow><TableHead>When</TableHead><TableHead>Email</TableHead><TableHead>IP</TableHead><TableHead>Result</TableHead></TableRow></TableHeader>
        <TableBody>{logins.data?.map((l, i) => <TableRow key={i}><TableCell>{new Date(l.at).toLocaleString()}</TableCell><TableCell>{l.email}</TableCell><TableCell>{l.ip}</TableCell><TableCell>{l.success ? "ok" : <Badge variant="destructive">{l.reason}</Badge>}</TableCell></TableRow>)}</TableBody>
      </Table>
    </div>
  );
}
