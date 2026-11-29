import { useState, type FormEvent } from "react";
import { useNavigate } from "@tanstack/react-router";
import { LogIn } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { PageHeader } from "@/components/common/PageHeader";
import { Panel } from "@/components/common/Panel";
import { FormField } from "@/components/common/FormField";
import { useLeague } from "@/features/league/store";
import { rolesOf } from "@/features/league/permissions";
import { useAuth } from "@/features/auth/auth-state";
import { RolePills, UserAvatar } from "./UserBits";
import { loginError } from "./login-error";

export function LoginPage() {
  return useAuth().mode === "api" ? <ApiLoginPage /> : <DemoLoginPage />;
}

/** Ingreso real: correo y contraseña contra el backend. La contraseña no se guarda en ningún lado. */
export function ApiLoginPage() {
  const auth = useAuth();
  const navigate = useNavigate();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string>();
  const [busy, setBusy] = useState(false);
  if (auth.mode !== "api") return null;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!email.trim() || !password) {
      setError("Ingresa tu correo y tu contraseña.");
      return;
    }
    setBusy(true);
    setError(undefined);
    try {
      const user = await auth.login(email.trim(), password);
      setPassword("");
      toast.success(`Ingresaste como ${user.name}`);
      void navigate({ to: "/" });
    } catch (err) {
      setPassword("");
      setError(loginError(err));
    } finally {
      setBusy(false);
    }
  };

  if (auth.user)
    return (
      <div className="mx-auto max-w-7xl">
        <PageHeader
          eyebrow="Mi cuenta"
          title="Ingresar"
          description={`Ya ingresaste como ${auth.user.name}.`}
        />
      </div>
    );

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Mi cuenta"
        title="Ingresar"
        description="Usa el correo y la contraseña de tu cuenta."
      />
      <Panel title="Iniciar sesión" className="max-w-md">
        <form onSubmit={submit} className="space-y-4" noValidate>
          <FormField label="Correo" htmlFor="login-email">
            <Input
              id="login-email"
              type="email"
              autoComplete="username"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              aria-invalid={!!error}
            />
          </FormField>
          <FormField label="Contraseña" error={error} htmlFor="login-password">
            <Input
              id="login-password"
              type="password"
              autoComplete="current-password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              aria-invalid={!!error}
            />
          </FormField>
          <Button type="submit" className="w-full font-semibold" disabled={busy}>
            <LogIn /> {busy ? "Ingresando…" : "Ingresar"}
          </Button>
        </form>
      </Panel>
    </div>
  );
}

/**
 * Ingreso de DEMOSTRACIÓN: se elige un usuario activo, sin contraseña.
 * No es autenticación: en modo api se usa ApiLoginPage contra el backend.
 */
function DemoLoginPage() {
  const { users, userRoles, currentUser, getTeam, login } = useLeague();
  const navigate = useNavigate();
  const active = users.filter((u) => u.active);

  return (
    <div className="mx-auto max-w-7xl">
      <PageHeader
        eyebrow="Modo demostración"
        title="Ingresar"
        description="Elige un usuario de ejemplo. Sin contraseñas ni tokens: el acceso real lo gestionará el backend."
      />
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-3">
        {active.map((u) => {
          const current = u.id === currentUser?.id;
          const team = u.teamId ? getTeam(u.teamId) : undefined;
          return (
            <article
              key={u.id}
              className="group relative overflow-hidden rounded-2xl border border-border bg-card p-5 shadow-card transition-all hover:-translate-y-0.5 hover:border-primary/30"
            >
              <div className="flex items-start gap-4">
                <UserAvatar user={u} size="lg" />
                <div className="min-w-0 flex-1">
                  <h3 className="truncate text-xl font-bold uppercase">{u.name}</h3>
                  <p className="truncate text-sm text-muted-foreground">
                    {u.email}
                    {team ? ` · ${team.name}` : ""}
                  </p>
                  <div className="mt-2">
                    <RolePills roles={rolesOf(u.id, userRoles)} />
                  </div>
                </div>
              </div>
              <Button
                className="mt-4 w-full font-semibold"
                disabled={current}
                onClick={() => {
                  const res = login(u.id);
                  if (!res.ok) {
                    toast.error("No se pudo ingresar", { description: res.error });
                    return;
                  }
                  toast.success(`Ingresaste como ${u.name}`, { description: "Modo demostración" });
                  navigate({ to: "/" });
                }}
              >
                <LogIn /> {current ? "Sesión actual" : "Ingresar"}
              </Button>
            </article>
          );
        })}
      </div>
    </div>
  );
}
