import { lazy, Suspense, type ComponentProps } from "react";

// Los gráficos usan Recharts (~380 kB): se cargan aparte, después del resto de la página.
const ActivityChartImpl = lazy(() =>
  import("@/components/dashboard/ActivityChart").then((m) => ({ default: m.ActivityChart })),
);
const TeamGoalsChartImpl = lazy(() =>
  import("@/features/stats/TeamGoalsChart").then((m) => ({ default: m.TeamGoalsChart })),
);

/** Marcador de posición con la misma altura que los gráficos (h-64), sin saltos de diseño. */
export function ChartSkeleton() {
  return (
    <div
      className="h-64 w-full animate-pulse rounded-xl bg-surface/50"
      role="status"
      aria-label="Cargando gráfico"
    />
  );
}

export function ActivityChart() {
  return (
    <Suspense fallback={<ChartSkeleton />}>
      <ActivityChartImpl />
    </Suspense>
  );
}

export function TeamGoalsChart(props: ComponentProps<typeof TeamGoalsChartImpl>) {
  return (
    <Suspense fallback={<ChartSkeleton />}>
      <TeamGoalsChartImpl {...props} />
    </Suspense>
  );
}
