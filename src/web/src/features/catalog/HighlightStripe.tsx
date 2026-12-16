import { Link } from 'react-router';

/** The lime stripe across the page, listing the cities with Events (each one filters the list). */
export function HighlightStripe({ cities }: { cities: string[] }) {
  if (cities.length === 0) {
    return null;
  }

  return (
    <section className="border-y-2 border-border bg-accent">
      <ul
        aria-label="Cidades com eventos"
        className="mx-auto flex max-w-6xl flex-wrap justify-between gap-4 px-5 py-5 font-display-caps text-lg"
      >
        {cities.map((city) => (
          <li key={city}>
            <Link to={`/?cidade=${encodeURIComponent(city)}`} className="hover:underline">
              ✦ {city}
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}
