import type { EventCategory } from '../../api/generated/model';
import { cn } from '../../lib/cn';
import { categoryList } from './categories';

/** "Todos · Shows · Esportes · Teatro & Comédia" chips that filter the upcoming list. */
export function CategoryTabs({
  selected,
  onSelect,
}: {
  selected?: EventCategory;
  onSelect: (category?: EventCategory) => void;
}) {
  const tabs: [EventCategory | undefined, string][] = [
    [undefined, 'Todos'],
    ...categoryList.map(([category, info]): [EventCategory, string] => [category, info.label]),
  ];

  return (
    <div role="tablist" aria-label="Categorias" className="flex flex-wrap gap-2">
      {tabs.map(([category, label]) => {
        const active = category === selected;
        return (
          <button
            key={label}
            type="button"
            role="tab"
            aria-selected={active}
            aria-controls="proximos-eventos"
            onClick={() => {
              onSelect(category);
            }}
            className={cn(
              'rounded-full border-2 border-border px-4 py-1.5 text-sm font-semibold',
              active ? 'bg-primary text-primary-foreground' : 'bg-card hover:bg-accent-soft',
            )}
          >
            {label}
          </button>
        );
      })}
    </div>
  );
}
