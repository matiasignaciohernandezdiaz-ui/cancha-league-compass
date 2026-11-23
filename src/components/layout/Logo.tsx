export function Logo({ compact = false }: { compact?: boolean }) {
  return (
    <div className="flex items-center gap-2.5">
      <div className="grid h-9 w-9 shrink-0 place-items-center rounded-xl bg-gradient-brand shadow-glow">
        <svg
          viewBox="0 0 24 24"
          className="h-5 w-5 text-primary-foreground"
          fill="none"
          stroke="currentColor"
          strokeWidth="2.2"
        >
          <rect x="3" y="5" width="18" height="14" rx="2" />
          <path d="M12 5v14" />
          <circle cx="12" cy="12" r="3" />
        </svg>
      </div>
      {!compact && (
        <div className="leading-none">
          <span className="font-display text-xl font-extrabold tracking-wide">
            CANCHA<span className="text-primary">PRO</span>
          </span>
          <span className="ml-1 rounded bg-secondary px-1 py-0.5 text-[10px] font-bold text-secondary-foreground align-top">
            AI
          </span>
        </div>
      )}
    </div>
  );
}
