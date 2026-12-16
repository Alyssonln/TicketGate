/** "🔥 Restam só N" behind the lime highlighter. */
export function LowStock({ available }: { available: number }) {
  return <span className="highlight text-xs font-bold">🔥 Restam só {available}</span>;
}
