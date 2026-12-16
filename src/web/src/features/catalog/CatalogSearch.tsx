import { useState, type SyntheticEvent } from 'react';
import { Button } from '../../components/ui/button';
import { dateRanges, type CatalogFilters, type DateRangeKey } from './catalogFilters';

const selectClass =
  'h-11 rounded-full border-2 border-border bg-card px-4 text-sm font-semibold focus-visible:outline-3 focus-visible:outline-ring';

/** The big search box with the city and date filters. */
export function CatalogSearch({
  filters,
  cities,
  onChange,
}: {
  filters: CatalogFilters;
  cities: string[];
  onChange: (filters: CatalogFilters) => void;
}) {
  const [search, setSearch] = useState(filters.search);

  const submit = (event: SyntheticEvent<HTMLFormElement>) => {
    event.preventDefault();
    onChange({ ...filters, search: search.trim() });
  };

  return (
    <div>
      <form role="search" onSubmit={submit} className="flex">
        <input
          type="search"
          aria-label="Buscar eventos"
          placeholder="Busque por eventos, artistas, cidades…"
          value={search}
          onChange={(event) => {
            setSearch(event.target.value);
          }}
          className="h-14 min-w-0 flex-1 rounded-l-button border-2 border-r-0 border-border bg-card px-5 text-base outline-none focus-visible:bg-accent-soft"
        />
        <Button type="submit" size="lg" className="h-14 rounded-l-none">
          Buscar
        </Button>
      </form>
      <div className="mt-3 flex flex-wrap gap-3">
        <select
          aria-label="Cidade"
          value={filters.city}
          onChange={(event) => {
            onChange({ ...filters, city: event.target.value });
          }}
          className={selectClass}
        >
          <option value="">📍 Todas as cidades</option>
          {cities.map((city) => (
            <option key={city} value={city}>
              {city}
            </option>
          ))}
        </select>
        <select
          aria-label="Data"
          value={filters.dateRange ?? ''}
          onChange={(event) => {
            onChange({
              ...filters,
              dateRange: (event.target.value || undefined) as DateRangeKey | undefined,
            });
          }}
          className={selectClass}
        >
          <option value="">📅 Todas as datas</option>
          {Object.entries(dateRanges).map(([key, label]) => (
            <option key={key} value={key}>
              {label}
            </option>
          ))}
        </select>
      </div>
    </div>
  );
}
