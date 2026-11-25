import {
  Area,
  AreaChart,
  CartesianGrid,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from "recharts";
import { useLeague } from "@/features/league/store";
import { weeklyActivity as computeWeeklyActivity } from "@/features/league/selectors";
import { useVisibleMatches } from "@/features/auth/useCan";

export function ActivityChart() {
  const matches = useVisibleMatches();
  const weeklyActivity = computeWeeklyActivity(matches);
  return (
    <div className="h-64 w-full">
      <ResponsiveContainer>
        <AreaChart data={weeklyActivity} margin={{ left: -20, right: 8, top: 8 }}>
          <defs>
            <linearGradient id="gGoles" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="var(--chart-1)" stopOpacity={0.5} />
              <stop offset="100%" stopColor="var(--chart-1)" stopOpacity={0} />
            </linearGradient>
            <linearGradient id="gPartidos" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="var(--chart-2)" stopOpacity={0.5} />
              <stop offset="100%" stopColor="var(--chart-2)" stopOpacity={0} />
            </linearGradient>
          </defs>
          <CartesianGrid stroke="var(--border)" vertical={false} />
          <XAxis
            dataKey="week"
            stroke="var(--muted-foreground)"
            fontSize={12}
            tickLine={false}
            axisLine={false}
          />
          <YAxis stroke="var(--muted-foreground)" fontSize={12} tickLine={false} axisLine={false} />
          <Tooltip
            contentStyle={{
              background: "var(--popover)",
              border: "1px solid var(--border)",
              borderRadius: 12,
              color: "var(--foreground)",
            }}
          />
          <Area
            type="monotone"
            dataKey="goles"
            name="Goles"
            stroke="var(--chart-1)"
            strokeWidth={2.5}
            fill="url(#gGoles)"
          />
          <Area
            type="monotone"
            dataKey="partidos"
            name="Partidos"
            stroke="var(--chart-2)"
            strokeWidth={2.5}
            fill="url(#gPartidos)"
          />
        </AreaChart>
      </ResponsiveContainer>
    </div>
  );
}
