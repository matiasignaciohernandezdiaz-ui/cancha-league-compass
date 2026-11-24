import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { useLeague } from "@/features/league/store";
import type { TeamPerformance } from "@/features/league/selectors";

/** Gráfico comparativo de goles a favor y en contra (mismo estilo que el gráfico del Panel). */
export function TeamGoalsChart({ rows }: { rows: TeamPerformance[] }) {
  const { getTeam } = useLeague();
  const data = rows.map((r) => ({ team: getTeam(r.teamId)?.short ?? "—", gf: r.gf, gc: r.gc }));
  if (data.length === 0)
    return (
      <p className="py-10 text-center text-sm text-muted-foreground">
        No hay partidos finalizados en este alcance.
      </p>
    );
  return (
    <div className="h-64 w-full">
      <ResponsiveContainer>
        <BarChart data={data} margin={{ left: -20, right: 8, top: 8 }}>
          <CartesianGrid stroke="var(--border)" vertical={false} />
          <XAxis
            dataKey="team"
            stroke="var(--muted-foreground)"
            fontSize={12}
            tickLine={false}
            axisLine={false}
          />
          <YAxis
            stroke="var(--muted-foreground)"
            fontSize={12}
            tickLine={false}
            axisLine={false}
            allowDecimals={false}
          />
          <Tooltip
            cursor={{ fill: "var(--surface)" }}
            contentStyle={{
              background: "var(--popover)",
              border: "1px solid var(--border)",
              borderRadius: 12,
              color: "var(--foreground)",
            }}
          />
          <Bar dataKey="gf" name="A favor" fill="var(--chart-1)" radius={[6, 6, 0, 0]} />
          <Bar dataKey="gc" name="En contra" fill="var(--chart-2)" radius={[6, 6, 0, 0]} />
        </BarChart>
      </ResponsiveContainer>
    </div>
  );
}
