import { useSearchParams } from 'react-router';
import {
  useListCatalogCities,
  useListEvents,
  useListTrendingEvents,
} from '../../api/generated/events/events';
import { CatalogSearch } from './CatalogSearch';
import { readFilters, toListParams, writeFilters, type CatalogFilters } from './catalogFilters';
import { CategoryTabs } from './CategoryTabs';
import { HighlightStripe } from './HighlightStripe';
import { okBody } from './responses';
import { TrendingCarousel } from './TrendingCarousel';
import { UpcomingEventList } from './UpcomingEventList';

/** The marketplace-style home: search and filters, "Em alta", the cities stripe and upcoming Events. */
export function HomePage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const filters = readFilters(searchParams);
  const setFilters = (next: CatalogFilters) => {
    setSearchParams(writeFilters(next));
  };

  const upcoming = useListEvents(toListParams(filters, new Date()), { query: { select: okBody } });
  const trending = useListTrendingEvents({ query: { select: okBody } });
  const cities = useListCatalogCities({ query: { select: okBody } });

  return (
    <main>
      <section className="mx-auto max-w-6xl px-5 pt-8">
        <div className="relative overflow-hidden rounded-card border-2 border-border bg-card p-6 sm:p-8 md:p-12">
          <span aria-hidden="true" className="absolute top-6 right-10 text-4xl text-event-violet">
            ✦
          </span>
          <h1 className="font-display-caps text-4xl sm:text-5xl md:text-6xl">
            Viva os <span className="highlight">melhores</span> momentos.
          </h1>
          <p className="mt-4 max-w-md text-muted-foreground">
            Shows, jogos e espetáculos perto de você. Pague com Pix e receba seu ingresso na hora.
          </p>
          <div className="mt-6 max-w-2xl">
            {/* Keyed by the search in the address, so the box follows links such as the cities stripe. */}
            <CatalogSearch
              key={filters.search}
              filters={filters}
              cities={cities.data ?? []}
              onChange={setFilters}
            />
          </div>
        </div>
      </section>

      <div className="mt-10">
        <HighlightStripe cities={cities.data ?? []} />
      </div>

      {trending.isSuccess && trending.data.length > 0 && (
        <section className="mx-auto mt-12 max-w-6xl px-5">
          <h2 className="font-display-caps text-3xl">
            <span className="wavy-underline">Em alta</span>
          </h2>
          <div className="mt-6">
            <TrendingCarousel events={trending.data} />
          </div>
        </section>
      )}

      <section id="proximos-eventos" className="mx-auto mt-14 max-w-6xl px-5 pb-16">
        <h2 className="font-display-caps text-3xl">
          <span className="wavy-underline">Próximos eventos</span>
        </h2>
        <div className="mt-6">
          <CategoryTabs
            selected={filters.category}
            onSelect={(category) => {
              setFilters({ ...filters, category });
            }}
          />
        </div>
        <div className="mt-6">
          {upcoming.isPending && <p role="status">Carregando eventos…</p>}
          {upcoming.isError && (
            <p role="alert">Não foi possível carregar os eventos. Tente de novo em instantes.</p>
          )}
          {upcoming.isSuccess && <UpcomingEventList events={upcoming.data} />}
        </div>
      </section>
    </main>
  );
}
